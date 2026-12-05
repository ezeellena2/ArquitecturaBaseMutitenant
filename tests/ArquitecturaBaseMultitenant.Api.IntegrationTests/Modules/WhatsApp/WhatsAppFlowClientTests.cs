using System.Net;
using System.Security.Cryptography;
using System.Text;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

public sealed class WhatsAppFlowClientTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task CreateAsync_handles_2xx_with_id_2xx_without_id_141006_4xx_429_5xx_and_timeout()
    {
        // 1. 2xx con id numérico -> Success.
        var okClient = CreateClient((req, _) =>
        {
            Assert.Equal(HttpMethod.Post, req.Method);
            Assert.Equal("https://graph.facebook.com/v26.0/waba-1/flows", req.RequestUri!.ToString());
            Assert.Equal("Bearer", req.Headers.Authorization?.Scheme);
            return Task.FromResult(JsonResponse(HttpStatusCode.OK, """{"id":"9988776655"}"""));
        });
        var created = await okClient.CreateAsync("waba-1", "tok", "Visita · v1 · ab63a1f9", Ct);
        Assert.Equal(WhatsAppFlowHttpOutcome.Success, created.Outcome);
        Assert.Equal("9988776655", created.MetaFlowId);

        // 2. 2xx sin id -> Uncertain (nunca se adopta por nombre).
        var missingIdClient = CreateClient((_, _) => Task.FromResult(JsonResponse(HttpStatusCode.OK, """{"success":true}""")));
        var missingId = await missingIdClient.CreateAsync("waba-1", "tok", "Visita · v1 · ab63a1f9", Ct);
        Assert.Equal(WhatsAppFlowHttpOutcome.Uncertain, missingId.Outcome);
        Assert.Null(missingId.MetaFlowId);

        // 3. 4xx con código Meta 141006 -> DefinitiveFailure con WhatsApp.Flow.AccountUnavailable.
        var noPaymentClient = CreateClient((_, _) => Task.FromResult(JsonResponse(HttpStatusCode.BadRequest,
            """{"error":{"message":"Sensitive meta text","code":141006}}""")));
        var noPayment = await noPaymentClient.CreateAsync("waba-1", "tok", "Visita · v1 · ab63a1f9", Ct);
        Assert.Equal(WhatsAppFlowHttpOutcome.DefinitiveFailure, noPayment.Outcome);
        Assert.Equal(WhatsAppErrors.FlowAccountUnavailableCode, noPayment.ErrorCode);

        // 4. Otro 4xx -> DefinitiveFailure con WhatsApp.Flow.ProviderRejected.
        var badReqClient = CreateClient((_, _) => Task.FromResult(JsonResponse(HttpStatusCode.BadRequest,
            """{"error":{"message":"Bad request","code":100}}""")));
        var badReq = await badReqClient.CreateAsync("waba-1", "tok", "Visita · v1 · ab63a1f9", Ct);
        Assert.Equal(WhatsAppFlowHttpOutcome.DefinitiveFailure, badReq.Outcome);
        Assert.Equal(WhatsAppErrors.FlowProviderRejectedCode, badReq.ErrorCode);

        // 5. 429, 503 y timeout -> Uncertain.
        var rateLimited = await CreateClient((_, _) => Task.FromResult(JsonResponse(HttpStatusCode.TooManyRequests, """{"error":{"code":4}}""")))
            .CreateAsync("waba-1", "tok", "Visita · v1 · ab63a1f9", Ct);
        Assert.Equal(WhatsAppFlowHttpOutcome.Uncertain, rateLimited.Outcome);

        var serverErr = await CreateClient((_, _) => Task.FromResult(JsonResponse(HttpStatusCode.ServiceUnavailable, "unavailable")))
            .CreateAsync("waba-1", "tok", "Visita · v1 · ab63a1f9", Ct);
        Assert.Equal(WhatsAppFlowHttpOutcome.Uncertain, serverErr.Outcome);

        var timedOut = await CreateClient((_, _) => throw new TaskCanceledException("Simulated HTTP timeout"))
            .CreateAsync("waba-1", "tok", "Visita · v1 · ab63a1f9", Ct);
        Assert.Equal(WhatsAppFlowHttpOutcome.Uncertain, timedOut.Outcome);
    }

    [Fact]
    public async Task UploadFlowJsonAsync_and_PublishAsync_extract_validation_pointers_without_meta_text_and_classify_141006()
    {
        var payload = """{"version":"7.3","screens":[]}"""u8.ToArray();

        // Upload 200 con validation_errors -> ValidationFailed con los pointers y sin texto libre.
        var uploadWithErrors = CreateClient(async (req, ct) =>
        {
            var body = await req.Content!.ReadAsStringAsync(ct);
            Assert.Contains("FLOW_JSON", body, StringComparison.Ordinal);
            return JsonResponse(HttpStatusCode.OK, """
                {
                  "success": true,
                  "validation_errors": [
                    {
                      "error": "INVALID_PROPERTY",
                      "message": "Texto interno de Meta que nunca sale",
                      "pointers": [
                        { "path": "screens[0].layout.children[0].children[1].label" }
                      ]
                    }
                  ]
                }
                """);
        });
        var uploadFail = await uploadWithErrors.UploadFlowJsonAsync("998877", "tok", payload, Ct);
        Assert.Equal(WhatsAppFlowHttpOutcome.ValidationFailed, uploadFail.Outcome);
        Assert.Equal(["screens[0].layout.children[0].children[1].label"], uploadFail.ValidationPointers);

        // Upload limpio -> Success.
        var uploadOk = await CreateClient((_, _) => Task.FromResult(JsonResponse(HttpStatusCode.OK, """{"success":true,"validation_errors":[]}""")))
            .UploadFlowJsonAsync("998877", "tok", payload, Ct);
        Assert.Equal(WhatsAppFlowHttpOutcome.Success, uploadOk.Outcome);

        // Publish con subcódigo 141006 -> AccountUnavailable.
        var pubNoPay = await CreateClient((_, _) => Task.FromResult(JsonResponse(HttpStatusCode.BadRequest,
            """{"error":{"code":100,"error_subcode":141006}}""")))
            .PublishAsync("998877", "tok", Ct);
        Assert.Equal(WhatsAppFlowHttpOutcome.DefinitiveFailure, pubNoPay.Outcome);
        Assert.Equal(WhatsAppErrors.FlowAccountUnavailableCode, pubNoPay.ErrorCode);
    }

    [Fact]
    public async Task VerifyAsync_checks_waba_owner_health_141006_and_downloads_asset_strictly_from_allowed_cdn_hosts_without_redirects_or_oversize()
    {
        var expectedBytes = """{"version":"7.3","screens":[{"id":"FORM"}]}"""u8.ToArray();
        var expectedSha = Convert.ToHexStringLower(SHA256.HashData(expectedBytes));

        // 1. Verificación exitosa descargando desde *.fbcdn.net sin Authorization header.
        var okVerify = CreateClient(
            graphHandler: (req, _) =>
            {
                var url = req.RequestUri!.PathAndQuery;
                if (url.Contains("/998877/assets", StringComparison.Ordinal))
                {
                    return Task.FromResult(JsonResponse(HttpStatusCode.OK, """
                        {"data":[{"name":"flow.json","asset_type":"FLOW_JSON","download_url":"https://scontent.xx.fbcdn.net/v/flow.json"}]}
                        """));
                }
                if (url.Contains("/waba-1/phone_numbers", StringComparison.Ordinal))
                {
                    return Task.FromResult(JsonResponse(HttpStatusCode.OK, """
                        {"data":[{"id":"111","health_status":{"can_send_message":"AVAILABLE"}}]}
                        """));
                }
                return Task.FromResult(JsonResponse(HttpStatusCode.OK, """
                    {"id":"998877","status":"PUBLISHED","validation_errors":[],"whatsapp_business_account":{"id":"waba-1"},"health_status":{"can_send_message":"AVAILABLE"}}
                    """));
            },
            assetHandler: (req, _) =>
            {
                Assert.Null(req.Headers.Authorization);
                Assert.Equal("scontent.xx.fbcdn.net", req.RequestUri!.Host);
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new ByteArrayContent(expectedBytes),
                });
            });

        var verified = await okVerify.VerifyAsync("waba-1", "998877", "tok", Ct);
        Assert.Equal(WhatsAppFlowHttpOutcome.Success, verified.Outcome);
        Assert.Equal(WhatsAppFlowRemoteStatus.Published, verified.RemoteStatus);
        Assert.Equal(expectedSha, verified.AssetSha256);

        // 2. Host no permitido (evilfbcdn.net) o redirección 302 o archivo > 1 MiB -> Mismatch sin seguir redirecciones.
        static Task<HttpResponseMessage> PublishedFlowGraph(HttpRequestMessage req, string downloadUrl)
        {
            var url = req.RequestUri!.PathAndQuery;
            if (url.Contains("/assets", StringComparison.Ordinal))
                return Task.FromResult(JsonResponse(HttpStatusCode.OK, $$$"""{"data":[{"asset_type":"FLOW_JSON","download_url":"{{{downloadUrl}}}"}]}"""));
            if (url.Contains("/phone_numbers", StringComparison.Ordinal))
                return Task.FromResult(JsonResponse(HttpStatusCode.OK, """{"data":[{"id":"111"}]}"""));
            return Task.FromResult(JsonResponse(HttpStatusCode.OK, """{"id":"998877","status":"PUBLISHED","whatsapp_business_account":{"id":"waba-1"}}"""));
        }

        var badHostClient = CreateClient(
            graphHandler: (req, _) => PublishedFlowGraph(req, "https://evilfbcdn.net/flow.json"),
            assetHandler: (_, _) => throw new InvalidOperationException("Must never request an untrusted host."));
        var badHost = await badHostClient.VerifyAsync("waba-1", "998877", "tok", Ct);
        Assert.Equal(WhatsAppFlowRemoteStatus.Mismatch, badHost.RemoteStatus);

        var redirectClient = CreateClient(
            graphHandler: (req, _) => PublishedFlowGraph(req, "https://mmg.whatsapp.net/flow.json"),
            assetHandler: (_, _) =>
            {
                var redirect = new HttpResponseMessage(HttpStatusCode.Found);
                redirect.Headers.Location = new Uri("https://evil.example.test/steal");
                return Task.FromResult(redirect);
            });
        var redirected = await redirectClient.VerifyAsync("waba-1", "998877", "tok", Ct);
        Assert.Equal(WhatsAppFlowRemoteStatus.Mismatch, redirected.RemoteStatus);

        var oversizedClient = CreateClient(
            graphHandler: (req, _) => PublishedFlowGraph(req, "https://mmg.whatsapp.net/flow.json"),
            assetHandler: (_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(new byte[WhatsAppFlowLimits.MaxFlowJsonBytes + 10]),
            }));
        var oversized = await oversizedClient.VerifyAsync("waba-1", "998877", "tok", Ct);
        Assert.Equal(WhatsAppFlowRemoteStatus.Mismatch, oversized.RemoteStatus);

        // 3. Salud BLOCKED con 141006 -> DefinitiveFailure(AccountUnavailable).
        var blocked141006 = CreateClient(
            graphHandler: (_, _) => Task.FromResult(JsonResponse(HttpStatusCode.OK, """
                {
                  "id": "998877",
                  "status": "PUBLISHED",
                  "whatsapp_business_account": { "id": "waba-1" },
                  "health_status": {
                    "can_send_message": "BLOCKED",
                    "entities": [
                      { "entity_type": "WABA", "can_send_message": "BLOCKED", "errors": [{ "error_code": 141006 }] }
                    ]
                  }
                }
                """)));
        var blockedRes = await blocked141006.VerifyAsync("waba-1", "998877", "tok", Ct);
        Assert.Equal(WhatsAppFlowHttpOutcome.DefinitiveFailure, blockedRes.Outcome);
        Assert.Equal(WhatsAppErrors.FlowAccountUnavailableCode, blockedRes.ErrorCode);
    }

    [Theory]
    [InlineData("DRAFT", WhatsAppFlowHttpOutcome.Success, WhatsAppFlowRemoteStatus.Draft, null)]
    [InlineData("THROTTLED", WhatsAppFlowHttpOutcome.Success, WhatsAppFlowRemoteStatus.Pending, null)]
    [InlineData("PENDING", WhatsAppFlowHttpOutcome.Success, WhatsAppFlowRemoteStatus.Pending, null)]
    [InlineData("DEPRECATED", WhatsAppFlowHttpOutcome.DefinitiveFailure, null, WhatsAppErrors.FlowProviderRejectedCode)]
    [InlineData("BLOCKED", WhatsAppFlowHttpOutcome.DefinitiveFailure, null, WhatsAppErrors.FlowProviderRejectedCode)]
    [InlineData("SOMETHING_NEW", WhatsAppFlowHttpOutcome.Uncertain, null, null)]
    public async Task VerifyAsync_maps_each_remote_flow_status(string status, WhatsAppFlowHttpOutcome outcome,
        WhatsAppFlowRemoteStatus? remoteStatus, string? errorCode)
    {
        var client = CreateClient((_, _) => Task.FromResult(JsonResponse(HttpStatusCode.OK,
            $$$"""{"id":"998877","status":"{{{status}}}","whatsapp_business_account":{"id":"waba-1"}}""")));

        var verified = await client.VerifyAsync("waba-1", "998877", "tok", Ct);

        Assert.Equal(outcome, verified.Outcome);
        Assert.Equal(remoteStatus, verified.RemoteStatus);
        Assert.Equal(errorCode, verified.ErrorCode);
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError, WhatsAppFlowHttpOutcome.Uncertain, null)]
    [InlineData(HttpStatusCode.TooManyRequests, WhatsAppFlowHttpOutcome.Uncertain, null)]
    [InlineData(HttpStatusCode.NotFound, WhatsAppFlowHttpOutcome.Success, WhatsAppFlowRemoteStatus.Mismatch)]
    public async Task VerifyAsync_treats_a_cdn_5xx_or_429_as_uncertain_and_other_errors_as_mismatch(HttpStatusCode cdnStatus,
        WhatsAppFlowHttpOutcome outcome, WhatsAppFlowRemoteStatus? remoteStatus)
    {
        var client = CreateClient(
            graphHandler: (req, _) =>
            {
                var url = req.RequestUri!.PathAndQuery;
                if (url.Contains("/assets", StringComparison.Ordinal))
                    return Task.FromResult(JsonResponse(HttpStatusCode.OK, """{"data":[{"asset_type":"FLOW_JSON","download_url":"https://mmg.whatsapp.net/flow.json"}]}"""));
                if (url.Contains("/phone_numbers", StringComparison.Ordinal))
                    return Task.FromResult(JsonResponse(HttpStatusCode.OK, """{"data":[{"id":"111"}]}"""));
                return Task.FromResult(JsonResponse(HttpStatusCode.OK, """{"id":"998877","status":"PUBLISHED","whatsapp_business_account":{"id":"waba-1"}}"""));
            },
            assetHandler: (_, _) => Task.FromResult(new HttpResponseMessage(cdnStatus)));

        var verified = await client.VerifyAsync("waba-1", "998877", "tok", Ct);

        Assert.Equal(outcome, verified.Outcome);
        Assert.Equal(remoteStatus, verified.RemoteStatus);
    }

    [Theory]
    [InlineData(4)]
    [InlineData(80007)]
    [InlineData(130429)]
    public async Task A_meta_rate_limit_in_a_4xx_is_uncertain_on_reads_and_a_rejection_on_posts(int metaCode)
    {
        var body = $$$"""{"error":{"code":{{{metaCode}}},"message":"Application request limit reached"}}""";
        var client = CreateClient((_, _) => Task.FromResult(JsonResponse(HttpStatusCode.BadRequest, body)));

        var verified = await client.VerifyAsync("waba-1", "998877", "tok", Ct);
        Assert.Equal(WhatsAppFlowHttpOutcome.Uncertain, verified.Outcome);

        var phones = await client.CheckWabaPhonesAsync("waba-1", "tok", Ct);
        Assert.Equal(WhatsAppFlowHttpOutcome.Uncertain, phones.Outcome);

        var created = await client.CreateAsync("waba-1", "tok", "Visita · v1 · 00000000", Ct);
        Assert.Equal(WhatsAppFlowHttpOutcome.DefinitiveFailure, created.Outcome);
        Assert.Equal(WhatsAppErrors.FlowProviderRejectedCode, created.ErrorCode);
    }

    [Fact]
    public async Task GetPreviewAsync_parses_business_facebook_com_preview_and_meta_offset_and_rejects_untrusted_hosts_or_errors()
    {
        var okClient = CreateClient((req, _) =>
        {
            Assert.Equal(HttpMethod.Get, req.Method);
            Assert.Equal("https://graph.facebook.com/v26.0/998877?fields=preview.invalidate(false)", req.RequestUri!.ToString());
            return Task.FromResult(JsonResponse(HttpStatusCode.OK, """
                {
                  "id": "998877",
                  "preview": {
                    "preview_url": "https://business.facebook.com/wa/manage/flows/998877/preview/?token=abc_123",
                    "expires_at": "2026-12-04T20:30:00+0000"
                  }
                }
                """));
        });

        var preview = await okClient.GetPreviewAsync("998877", "tok", Ct);
        Assert.Equal(WhatsAppFlowHttpOutcome.Success, preview.Outcome);
        Assert.Equal("https://business.facebook.com/wa/manage/flows/998877/preview/?token=abc_123", preview.PreviewUrl);
        Assert.Equal(new DateTime(2026, 12, 4, 20, 30, 0, DateTimeKind.Utc), preview.ExpiresAtUtc);
        Assert.Equal(nameof(WhatsAppFlowPreviewResult), preview.ToString());

        var untrustedClient = CreateClient((_, _) => Task.FromResult(JsonResponse(HttpStatusCode.OK, """
            {
              "id": "998877",
              "preview": {
                "preview_url": "https://evilfacebook.com/wa/manage/flows/998877/preview/",
                "expires_at": "2026-12-04T20:30:00Z"
              }
            }
            """)));
        var untrusted = await untrustedClient.GetPreviewAsync("998877", "tok", Ct);
        Assert.Equal(WhatsAppFlowHttpOutcome.DefinitiveFailure, untrusted.Outcome);
        Assert.Equal(WhatsAppErrors.FlowPreviewUnavailableCode, untrusted.ErrorCode);

        var timedOutClient = CreateClient((_, _) => throw new TaskCanceledException("Simulated timeout"));
        var timedOut = await timedOutClient.GetPreviewAsync("998877", "tok", Ct);
        Assert.Equal(WhatsAppFlowHttpOutcome.Uncertain, timedOut.Outcome);
    }

    private static WhatsAppFlowClient CreateClient(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> graphHandler,
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>>? assetHandler = null)
    {
        var graph = new HttpClient(new DelegateHandler(graphHandler))
        {
            BaseAddress = new Uri("https://graph.facebook.com/"),
        };
        var asset = new HttpClient(new DelegateHandler(assetHandler ?? ((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound)))));
        var options = Options.Create(new WhatsAppOptions { GraphApiVersion = "v26.0" });
        return new WhatsAppFlowClient(graph, new FixedHttpClientFactory(asset), options);
    }

    private static HttpResponseMessage JsonResponse(HttpStatusCode status, string json) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private sealed class FixedHttpClientFactory(HttpClient client) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => client;
    }

    private sealed class DelegateHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            send(request, cancellationToken);
    }
}

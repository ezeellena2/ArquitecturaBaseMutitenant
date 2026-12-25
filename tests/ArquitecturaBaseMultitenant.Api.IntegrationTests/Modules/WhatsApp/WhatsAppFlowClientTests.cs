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
    public async Task VerifyAsync_keeps_an_error_when_Meta_omits_the_pointer_path()
    {
        var client = CreateClient((request, _) =>
        {
            Assert.Contains("validation_errors", request.RequestUri!.Query, StringComparison.Ordinal);
            return Task.FromResult(JsonResponse(HttpStatusCode.OK,
                """{"id":"998877","status":"DRAFT","validation_errors":[{"pointers":[{"path":" "}]}]}"""));
        });

        var result = await client.VerifyAsync("waba-1", "998877", "tok", Ct);

        Assert.Equal(WhatsAppFlowHttpOutcome.ValidationFailed, result.Outcome);
        Assert.Equal(["screens"], result.ValidationPointers);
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

    private const string FlowName = "Visita · v1 · ab63a1f9";
    private const string DeprecatePath = "/v26.0/998877/deprecate";
    private const string StatePath = "/v26.0/998877?fields=id,name,status,whatsapp_business_account";
    private const string ListPath = "/v26.0/waba-1/flows?fields=id&limit=100";

    [Fact]
    public async Task DeprecateAsync_takes_a_2xx_with_success_as_definitive_and_posts_once_without_querying()
    {
        var requests = new List<string>();
        var client = CreateClient((req, _) =>
        {
            requests.Add(req.Method.Method + " " + req.RequestUri!.PathAndQuery);
            Assert.Equal("Bearer", req.Headers.Authorization?.Scheme);
            Assert.Equal("tok", req.Headers.Authorization?.Parameter);
            return Task.FromResult(JsonResponse(HttpStatusCode.OK, """{"success":true}"""));
        });

        var outcome = await client.DeprecateAsync("waba-1", "998877", FlowName, "tok", Ct);

        Assert.Equal(WhatsAppFlowDeprecationOutcome.Deprecated, outcome);
        Assert.Equal(["POST " + DeprecatePath], requests);
    }

    [Theory]
    [InlineData("5xx")]
    [InlineData("429")]
    [InlineData("timeout")]
    [InlineData("2xx-ilegible")]
    [InlineData("4xx-ilegible")]
    [InlineData("2xx-sin-success")]
    public async Task DeprecateAsync_leaves_a_5xx_429_timeout_unreadable_body_or_a_2xx_without_success_uncertain_without_repeating(string reply)
    {
        var requests = new List<string>();
        var client = CreateClient((req, _) =>
        {
            requests.Add(req.Method.Method + " " + req.RequestUri!.PathAndQuery);
            return reply switch
            {
                "5xx" => Task.FromResult(JsonResponse(HttpStatusCode.ServiceUnavailable, "unavailable")),
                "429" => Task.FromResult(JsonResponse(HttpStatusCode.TooManyRequests, """{"error":{"code":4}}""")),
                "timeout" => throw new TaskCanceledException("Simulated HTTP timeout"),
                "2xx-ilegible" => Task.FromResult(JsonResponse(HttpStatusCode.OK, "<html>ok</html>")),
                "4xx-ilegible" => Task.FromResult(JsonResponse(HttpStatusCode.BadRequest, "<html>bad</html>")),
                _ => Task.FromResult(JsonResponse(HttpStatusCode.OK, """{"id":"998877"}""")),
            };
        });

        var outcome = await client.DeprecateAsync("waba-1", "998877", FlowName, "tok", Ct);

        Assert.Equal(WhatsAppFlowDeprecationOutcome.Uncertain, outcome);
        Assert.Equal(["POST " + DeprecatePath], requests);
    }

    [Theory]
    [InlineData("PUBLISHED", WhatsAppFlowDeprecationOutcome.Rejected)]
    [InlineData("DEPRECATED", WhatsAppFlowDeprecationOutcome.Deprecated)]
    public async Task DeprecateAsync_queries_after_a_2xx_with_success_false_so_a_flow_still_published_is_a_rejection(string status,
        WhatsAppFlowDeprecationOutcome expected)
    {
        // Revisión E17: Meta contesta 200 {"success":false}. Si quedara «sin confirmar», la consulta lo vería publicado, el POST se
        // repetiría y el ciclo nunca sumaría un intento. Se consulta una vez, como un 4xx, y se clasifica.
        var requests = new List<string>();
        var client = CreateClient((req, _) =>
        {
            requests.Add(req.Method.Method + " " + req.RequestUri!.PathAndQuery);
            return Task.FromResult(req.Method == HttpMethod.Post
                ? JsonResponse(HttpStatusCode.OK, """{"success":false}""")
                : JsonResponse(HttpStatusCode.OK,
                    $$$"""{"id":"998877","name":"{{{FlowName}}}","status":"{{{status}}}","whatsapp_business_account":{"id":"waba-1"}}"""));
        });

        var outcome = await client.DeprecateAsync("waba-1", "998877", FlowName, "tok", Ct);

        Assert.Equal(expected, outcome);
        Assert.Equal(["POST " + DeprecatePath, "GET " + StatePath], requests);
    }

    [Theory]
    [InlineData("DEPRECATED", "998877", FlowName, "waba-1", WhatsAppFlowDeprecationOutcome.Deprecated)]
    [InlineData("PUBLISHED", "998877", FlowName, "waba-1", WhatsAppFlowDeprecationOutcome.Rejected)]
    [InlineData("DRAFT", "998877", FlowName, "waba-1", WhatsAppFlowDeprecationOutcome.Rejected)]
    [InlineData("BLOCKED", "998877", FlowName, "waba-1", WhatsAppFlowDeprecationOutcome.Rejected)]
    [InlineData("DEPRECATED", "998877", FlowName, "waba-otra", WhatsAppFlowDeprecationOutcome.Rejected)]
    [InlineData("DEPRECATED", "998877", "Otro · v1 · 00000000", "waba-1", WhatsAppFlowDeprecationOutcome.Rejected)]
    [InlineData("DEPRECATED", "111222", FlowName, "waba-1", WhatsAppFlowDeprecationOutcome.Rejected)]
    public async Task DeprecateAsync_queries_the_flow_by_id_name_and_waba_after_a_4xx_and_never_repeats_the_post(string status,
        string remoteId, string remoteName, string remoteWaba, WhatsAppFlowDeprecationOutcome expected)
    {
        // Lección 1 (R1021a #1): un 4xx no se lee como «sin efecto» ni se repite; se consulta una vez y se clasifica. «Ya deprecado» es éxito.
        var requests = new List<string>();
        var client = CreateClient((req, _) =>
        {
            requests.Add(req.Method.Method + " " + req.RequestUri!.PathAndQuery);
            return Task.FromResult(req.Method == HttpMethod.Post
                ? JsonResponse(HttpStatusCode.BadRequest, """{"error":{"message":"Texto interno de Meta","code":100}}""")
                : JsonResponse(HttpStatusCode.OK,
                    $$$"""{"id":"{{{remoteId}}}","name":"{{{remoteName}}}","status":"{{{status}}}","whatsapp_business_account":{"id":"{{{remoteWaba}}}"}}"""));
        });

        var outcome = await client.DeprecateAsync("waba-1", "998877", FlowName, "tok", Ct);

        Assert.Equal(expected, outcome);
        Assert.Equal(["POST " + DeprecatePath, "GET " + StatePath], requests);
    }

    [Theory]
    [InlineData("5xx", WhatsAppFlowDeprecationOutcome.Uncertain)]
    [InlineData("timeout", WhatsAppFlowDeprecationOutcome.Uncertain)]
    [InlineData("sin-estado", WhatsAppFlowDeprecationOutcome.Uncertain)]
    [InlineData("401", WhatsAppFlowDeprecationOutcome.Rejected)]
    public async Task DeprecateAsync_after_a_4xx_is_uncertain_when_the_query_is_and_rejected_when_meta_refuses_it(string queryReply,
        WhatsAppFlowDeprecationOutcome expected)
    {
        var requests = new List<string>();
        var client = CreateClient((req, _) =>
        {
            requests.Add(req.Method.Method + " " + req.RequestUri!.PathAndQuery);
            if (req.Method == HttpMethod.Post)
                return Task.FromResult(JsonResponse(HttpStatusCode.BadRequest, """{"error":{"code":100}}"""));
            return queryReply switch
            {
                "5xx" => Task.FromResult(JsonResponse(HttpStatusCode.InternalServerError, "error")),
                "timeout" => throw new TaskCanceledException("Simulated HTTP timeout"),
                "sin-estado" => Task.FromResult(JsonResponse(HttpStatusCode.OK,
                    $$$"""{"id":"998877","name":"{{{FlowName}}}","whatsapp_business_account":{"id":"waba-1"}}""")),
                _ => Task.FromResult(JsonResponse(HttpStatusCode.Unauthorized, """{"error":{"code":190}}""")),
            };
        });

        var outcome = await client.DeprecateAsync("waba-1", "998877", FlowName, "tok", Ct);

        Assert.Equal(expected, outcome);
        Assert.Equal(["POST " + DeprecatePath, "GET " + StatePath], requests);
    }

    [Theory]
    [InlineData("""{"data":[]}""", WhatsAppFlowDeprecationOutcome.Deprecated)]
    [InlineData("""{"data":[{"id":"998877"}]}""", WhatsAppFlowDeprecationOutcome.Uncertain)]
    public async Task DeprecateAsync_after_a_4xx_has_nothing_to_retire_only_if_the_flow_is_gone_from_its_account(string list,
        WhatsAppFlowDeprecationOutcome expected)
    {
        // Un 404 de la consulta no dice si el Flow no existe o si no se lo puede ver: lo decide el listado de su cuenta.
        var requests = new List<string>();
        var client = CreateClient((req, _) =>
        {
            requests.Add(req.Method.Method + " " + req.RequestUri!.PathAndQuery);
            return Task.FromResult(req.RequestUri.PathAndQuery == ListPath
                ? JsonResponse(HttpStatusCode.OK, list)
                : JsonResponse(HttpStatusCode.NotFound, """{"error":{"code":100}}"""));
        });

        Assert.Equal(expected, await client.DeprecateAsync("waba-1", "998877", FlowName, "tok", Ct));

        Assert.Equal(["POST " + DeprecatePath, "GET " + StatePath, "GET " + ListPath], requests);
    }

    [Theory]
    [InlineData("PUBLISHED", WhatsAppFlowDeprecationCheck.Published)]
    [InlineData("DEPRECATED", WhatsAppFlowDeprecationCheck.Deprecated)]
    [InlineData("deprecated", WhatsAppFlowDeprecationCheck.Deprecated)]
    [InlineData("DRAFT", WhatsAppFlowDeprecationCheck.Draft)]
    // Frenado o limitado por Meta sigue publicado: «THROTTLED» todavía se abre, y los dos se pueden retirar.
    [InlineData("THROTTLED", WhatsAppFlowDeprecationCheck.Published)]
    [InlineData("BLOCKED", WhatsAppFlowDeprecationCheck.Published)]
    [InlineData("SOMETHING_NEW", WhatsAppFlowDeprecationCheck.Uncertain)]
    public async Task CheckDeprecationAsync_reads_the_status_of_the_flow_with_that_id_name_and_waba(string status,
        WhatsAppFlowDeprecationCheck expected)
    {
        var requests = new List<string>();
        var client = CreateClient((req, _) =>
        {
            requests.Add(req.Method.Method + " " + req.RequestUri!.PathAndQuery);
            return Task.FromResult(JsonResponse(HttpStatusCode.OK,
                $$$"""{"id":"998877","name":"{{{FlowName}}}","status":"{{{status}}}","whatsapp_business_account":{"id":"waba-1"}}"""));
        });

        var check = await client.CheckDeprecationAsync("waba-1", "998877", FlowName, "tok", Ct);

        Assert.Equal(expected, check);
        Assert.Equal(["GET " + StatePath], requests);
    }

    [Theory]
    [InlineData("5xx", WhatsAppFlowDeprecationCheck.Uncertain)]
    [InlineData("429", WhatsAppFlowDeprecationCheck.Uncertain)]
    [InlineData("timeout", WhatsAppFlowDeprecationCheck.Uncertain)]
    [InlineData("ilegible", WhatsAppFlowDeprecationCheck.Uncertain)]
    [InlineData("limite-meta", WhatsAppFlowDeprecationCheck.Uncertain)]
    [InlineData("sin-waba", WhatsAppFlowDeprecationCheck.Uncertain)]
    [InlineData("otro-id", WhatsAppFlowDeprecationCheck.Mismatch)]
    [InlineData("otro-nombre", WhatsAppFlowDeprecationCheck.Mismatch)]
    [InlineData("otra-waba", WhatsAppFlowDeprecationCheck.Mismatch)]
    [InlineData("401-sin-json", WhatsAppFlowDeprecationCheck.NoAccess)]
    [InlineData("token-vencido", WhatsAppFlowDeprecationCheck.NoAccess)]
    [InlineData("sin-permiso", WhatsAppFlowDeprecationCheck.NoAccess)]
    [InlineData("403", WhatsAppFlowDeprecationCheck.NoAccess)]
    public async Task CheckDeprecationAsync_tells_a_doubt_from_another_flow_and_from_a_token_without_access(
        string reply, WhatsAppFlowDeprecationCheck expected)
    {
        var requests = new List<string>();
        var client = CreateClient((req, _) =>
        {
            requests.Add(req.Method.Method + " " + req.RequestUri!.PathAndQuery);
            return reply switch
            {
                "5xx" => Task.FromResult(JsonResponse(HttpStatusCode.BadGateway, "bad gateway")),
                "429" => Task.FromResult(JsonResponse(HttpStatusCode.TooManyRequests, """{"error":{"code":4}}""")),
                "timeout" => throw new TaskCanceledException("Simulated HTTP timeout"),
                "ilegible" => Task.FromResult(JsonResponse(HttpStatusCode.OK, "{\"id\":")),
                "limite-meta" => Task.FromResult(JsonResponse(HttpStatusCode.BadRequest, """{"error":{"code":80007}}""")),
                "sin-waba" => Task.FromResult(JsonResponse(HttpStatusCode.OK, $$"""{"id":"998877","name":"{{FlowName}}","status":"DEPRECATED"}""")),
                "otro-id" => Task.FromResult(Remote("111222", FlowName, "waba-1")),
                "otro-nombre" => Task.FromResult(Remote("998877", "Otro · v1 · 00000000", "waba-1")),
                "otra-waba" => Task.FromResult(Remote("998877", FlowName, "waba-otra")),
                "401-sin-json" => Task.FromResult(JsonResponse(HttpStatusCode.Unauthorized, "<html>unauthorized</html>")),
                "token-vencido" => Task.FromResult(JsonResponse(HttpStatusCode.BadRequest, """{"error":{"code":190}}""")),
                "sin-permiso" => Task.FromResult(JsonResponse(HttpStatusCode.BadRequest, """{"error":{"code":200}}""")),
                _ => Task.FromResult(JsonResponse(HttpStatusCode.Forbidden, """{"error":{"code":10}}""")),
            };
        });

        var check = await client.CheckDeprecationAsync("waba-1", "998877", FlowName, "tok", Ct);

        // Nada de esto prueba que el Flow no exista, y ninguno pide el listado de la cuenta.
        Assert.Equal(expected, check);
        Assert.Equal(["GET " + StatePath], requests);

        static HttpResponseMessage Remote(string id, string name, string waba) => JsonResponse(HttpStatusCode.OK,
            $$$"""{"id":"{{{id}}}","name":"{{{name}}}","status":"PUBLISHED","whatsapp_business_account":{"id":"{{{waba}}}"}}""");
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound, "ausente", WhatsAppFlowDeprecationCheck.Missing)]
    [InlineData(HttpStatusCode.BadRequest, "ausente", WhatsAppFlowDeprecationCheck.Missing)]
    [InlineData(HttpStatusCode.NotFound, "sin-ninguno", WhatsAppFlowDeprecationCheck.Missing)]
    [InlineData(HttpStatusCode.NotFound, "presente", WhatsAppFlowDeprecationCheck.Uncertain)]
    [InlineData(HttpStatusCode.NotFound, "5xx", WhatsAppFlowDeprecationCheck.Uncertain)]
    [InlineData(HttpStatusCode.NotFound, "timeout", WhatsAppFlowDeprecationCheck.Uncertain)]
    [InlineData(HttpStatusCode.NotFound, "ilegible", WhatsAppFlowDeprecationCheck.Uncertain)]
    [InlineData(HttpStatusCode.NotFound, "sin-datos", WhatsAppFlowDeprecationCheck.Uncertain)]
    [InlineData(HttpStatusCode.NotFound, "sin-id", WhatsAppFlowDeprecationCheck.Uncertain)]
    [InlineData(HttpStatusCode.NotFound, "sin-cursor", WhatsAppFlowDeprecationCheck.Uncertain)]
    [InlineData(HttpStatusCode.NotFound, "sin-fin", WhatsAppFlowDeprecationCheck.Uncertain)]
    [InlineData(HttpStatusCode.NotFound, "404", WhatsAppFlowDeprecationCheck.Uncertain)]
    [InlineData(HttpStatusCode.NotFound, "sin-acceso", WhatsAppFlowDeprecationCheck.NoAccess)]
    public async Task CheckDeprecationAsync_only_takes_a_flow_as_missing_when_the_complete_list_of_its_account_lacks_it(
        HttpStatusCode query, string list, WhatsAppFlowDeprecationCheck expected)
    {
        // El peor caso: un token que lee la cuenta de a páginas, y el Flow recién en la segunda.
        const string Next = """,{"id":"2"}],"paging":{"cursors":{"after":"c1"},"next":"https://graph.facebook.com/next"}}""";
        var requests = new List<string>();
        var client = CreateClient((req, _) =>
        {
            requests.Add(req.RequestUri!.PathAndQuery);
            Assert.Equal("tok", req.Headers.Authorization?.Parameter);
            if (req.RequestUri.PathAndQuery == StatePath)
                return Task.FromResult(JsonResponse(query, """{"error":{"code":100}}"""));
            Assert.StartsWith(ListPath, req.RequestUri.PathAndQuery, StringComparison.Ordinal);
            var first = req.RequestUri.PathAndQuery == ListPath;
            return list switch
            {
                "sin-ninguno" => Task.FromResult(JsonResponse(HttpStatusCode.OK, """{"data":[]}""")),
                "5xx" => Task.FromResult(first ? Page("""{"data":[{"id":"1"}""" + Next) : JsonResponse(HttpStatusCode.BadGateway, "bad gateway")),
                "timeout" => first ? Task.FromResult(Page("""{"data":[{"id":"1"}""" + Next)) : throw new TaskCanceledException("Simulated HTTP timeout"),
                "ilegible" => Task.FromResult(JsonResponse(HttpStatusCode.OK, "{\"data\":")),
                "sin-datos" => Task.FromResult(JsonResponse(HttpStatusCode.OK, """{"paging":{}}""")),
                "sin-id" => Task.FromResult(JsonResponse(HttpStatusCode.OK, """{"data":[{"name":"Otro"}]}""")),
                "sin-cursor" => Task.FromResult(Page("""{"data":[{"id":"1"}],"paging":{"next":"https://graph.facebook.com/next"}}""")),
                "sin-fin" => Task.FromResult(Page("""{"data":[{"id":"1"}""" + Next)),
                "404" => Task.FromResult(JsonResponse(HttpStatusCode.NotFound, """{"error":{"code":100}}""")),
                "sin-acceso" => Task.FromResult(JsonResponse(HttpStatusCode.BadRequest, """{"error":{"code":190}}""")),
                "presente" when !first => Task.FromResult(Page("""{"data":[{"id":"998877"}]}""")),
                _ => Task.FromResult(first ? Page("""{"data":[{"id":"1"}""" + Next)
                    : Page("""{"data":[{"id":"3"}],"paging":{"cursors":{"after":"c2"}}}""")),
            };
        });

        var check = await client.CheckDeprecationAsync("waba-1", "998877", FlowName, "tok", Ct);

        Assert.Equal(expected, check);
        Assert.Equal([StatePath, ListPath], requests.Take(2));
        if (list is "ausente" or "presente") Assert.Equal([ListPath + "&after=c1"], requests.Skip(2));

        static HttpResponseMessage Page(string json) => JsonResponse(HttpStatusCode.OK, json);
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

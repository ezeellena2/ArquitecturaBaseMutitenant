using System.Net;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Polly;
using Polly.CircuitBreaker;
using Polly.RateLimiting;
using Polly.Timeout;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>
/// Pruebas unitarias de <see cref="WhatsAppTemplateClient"/> sobre <see cref="WhatsAppMetaGraphClient"/> y
/// <see cref="WhatsAppMetaJson"/>: alta con ejemplos y botón, borrado, listado paginado, límite de mensajería y
/// clasificación de errores de Meta (subcódigo 2388024, código numérico, JSON inválido, red y timeout).
/// </summary>
public sealed class WhatsAppTemplateClientTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task CreateAsync_sends_versioned_request_with_bearer_and_parses_template_response()
    {
        HttpRequestMessage? captured = null;
        string? capturedBody = null;
        using var handler = new StubHandler(async (request, ct) =>
        {
            captured = request;
            capturedBody = await request.Content!.ReadAsStringAsync(ct);
            return JsonResponse(HttpStatusCode.OK, """{"id":"123456","status":"APPROVED","category":"MARKETING"}""");
        });
        var client = CreateClient(handler);
        var submission = new WhatsAppTemplateSubmission("promo_verano", "es_AR", WhatsAppTemplateCategory.Marketing,
            "Hola {{1}}, promo!", ["Ana"], "No recibir más");

        var result = await client.CreateAsync("waba-99", "secret-token", submission, Ct);

        Assert.True(result.IsSuccess);
        Assert.Equal(("123456", "promo_verano", "es_AR", WhatsAppTemplateStatus.Approved, WhatsAppTemplateCategory.Marketing),
            (result.Value.MetaTemplateId, result.Value.MetaName, result.Value.MetaLanguage, result.Value.Status, result.Value.Category));
        Assert.NotNull(captured);
        Assert.Equal(HttpMethod.Post, captured.Method);
        Assert.Equal("https://graph.facebook.com/v23.0/waba-99/message_templates", captured.RequestUri!.ToString());
        Assert.Equal("Bearer", captured.Headers.Authorization?.Scheme);
        Assert.Equal("secret-token", captured.Headers.Authorization?.Parameter);

        using var payload = JsonDocument.Parse(capturedBody!);
        Assert.Equal("promo_verano", payload.RootElement.GetProperty("name").GetString());
        Assert.Equal("MARKETING", payload.RootElement.GetProperty("category").GetString());
        Assert.Equal(2, payload.RootElement.GetProperty("components").GetArrayLength());
    }

    [Fact]
    public async Task CreateAsync_uploads_a_pdf_sample_before_submitting_a_document_template()
    {
        var uploads = 0;
        var length = 0;
        using var handler = new StubHandler(async (request, ct) =>
        {
            var uri = request.RequestUri!;
            Assert.Equal("graph.facebook.com", uri.Host);
            Assert.Equal("tok", request.Headers.Authorization?.Parameter);
            switch (++uploads)
            {
                case 1:
                    Assert.Equal("/v23.0/123/uploads", uri.AbsolutePath);
                    Assert.Contains("file_name=sample.pdf", uri.Query);
                    Assert.Contains("file_type=application%2Fpdf", uri.Query);
                    var query = Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(uri.Query);
                    length = int.Parse(query["file_length"].ToString(), System.Globalization.CultureInfo.InvariantCulture);
                    return JsonResponse(HttpStatusCode.OK, """{"id":"upload:session?sig=sample"}""");
                case 2:
                    Assert.Equal("/v23.0/upload:session", uri.AbsolutePath);
                    Assert.Equal("?sig=sample", uri.Query);
                    Assert.Equal("OAuth", request.Headers.Authorization?.Scheme);
                    Assert.Equal("0", Assert.Single(request.Headers.GetValues("file_offset")));
                    Assert.Equal("application/pdf", request.Content!.Headers.ContentType?.MediaType);
                    var sample = await request.Content.ReadAsByteArrayAsync(ct);
                    Assert.Equal(length, sample.Length);
                    Assert.StartsWith("%PDF-", System.Text.Encoding.ASCII.GetString(sample, 0, 5));
                    return JsonResponse(HttpStatusCode.OK, """{"h":"2:sample"}""");
                default:
                    Assert.Equal("/v23.0/waba-1/message_templates", uri.AbsolutePath);
                    using (var payload = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(ct)))
                    {
                        var header = payload.RootElement.GetProperty("components")[0];
                        Assert.Equal("HEADER", header.GetProperty("type").GetString());
                        Assert.Equal("DOCUMENT", header.GetProperty("format").GetString());
                        Assert.Equal("2:sample", header.GetProperty("example").GetProperty("header_handle")[0].GetString());
                    }
                    return JsonResponse(HttpStatusCode.OK, """{"id":"123456","status":"PENDING"}""");
            }
        });
        var submission = new WhatsAppTemplateSubmission("comprobante", "es_AR", WhatsAppTemplateCategory.Utility, "Tu comprobante", [], null)
        {
            HeaderFormat = WhatsAppTemplateHeaderFormat.Document,
        };

        var result = await CreateClient(handler, "123").CreateAsync("waba-1", "tok", submission, Ct);

        Assert.True(result.IsSuccess);
        Assert.Equal(3, uploads);
        Assert.Equal(WhatsAppTemplateHeaderFormat.Document, result.Value.HeaderFormat);
    }

    [Fact]
    public async Task CreateAsync_does_not_submit_the_template_when_meta_rejects_the_sample()
    {
        var calls = 0;
        using var handler = new StubHandler((_, _) =>
        {
            var response = ++calls == 1
                ? JsonResponse(HttpStatusCode.OK, """{"id":"upload:session"}""")
                : JsonResponse(HttpStatusCode.BadRequest, """{"error":{"code":100,"message":"private provider details"}}""");
            return Task.FromResult(response);
        });
        var submission = new WhatsAppTemplateSubmission("comprobante", "es_AR", WhatsAppTemplateCategory.Utility, "Tu comprobante", [], null)
        {
            HeaderFormat = WhatsAppTemplateHeaderFormat.Document,
        };

        var result = await CreateClient(handler, "123").CreateAsync("waba-1", "tok", submission, Ct);

        Assert.True(result.IsFailure);
        Assert.Equal("100", result.Error.Metadata?["metaCode"]);
        Assert.Equal(2, calls);
    }

    [Fact]
    public async Task ListAsync_reads_the_document_component_without_exposing_the_sample()
    {
        using var handler = new StubHandler((request, _) =>
        {
            Assert.Contains("components", request.RequestUri!.Query);
            return Task.FromResult(JsonResponse(HttpStatusCode.OK,
                """{"data":[{"id":"51","name":"comprobante","language":"es_AR","components":[{"type":"HEADER","format":"DOCUMENT","example":{"header_handle":["private"]}}]},{"id":"52","name":"saludo","language":"es_AR","components":[{"type":"BODY","text":"Hola"}]}]}"""));
        });

        var result = await CreateClient(handler).ListAsync("waba-1", "tok", Ct);

        Assert.True(result.IsSuccess);
        Assert.Equal(WhatsAppTemplateHeaderFormat.Document, result.Value[0].HeaderFormat);
        Assert.Null(result.Value[1].HeaderFormat);
    }

    [Fact]
    public async Task CreateAsync_does_not_contact_meta_until_the_document_rollout_is_enabled()
    {
        using var handler = new StubHandler((_, _) => throw new InvalidOperationException("Unexpected call to Meta."));
        var submission = new WhatsAppTemplateSubmission("comprobante", "es_AR", WhatsAppTemplateCategory.Utility, "Tu comprobante", [], null)
        {
            HeaderFormat = WhatsAppTemplateHeaderFormat.Document,
        };

        var result = await CreateClient(handler, "123", enableDocumentTemplates: false)
            .CreateAsync("waba-1", "tok", submission, Ct);

        Assert.True(result.IsFailure);
        Assert.Equal("document_templates_disabled", result.Error.Metadata?["metaCode"]);
    }

    [Fact]
    public async Task CreateAsync_maps_already_exists_subcode_to_TemplateNameTaken()
    {
        using var handler = new StubHandler((_, _) => Task.FromResult(JsonResponse(HttpStatusCode.BadRequest,
            """{"error":{"code":100,"error_subcode":2388024,"message":"Duplicate template secret"}}""")));
        var client = CreateClient(handler);
        var submission = new WhatsAppTemplateSubmission("aviso", "es_AR", WhatsAppTemplateCategory.Utility, "Hola", [], null);

        var result = await client.CreateAsync("waba-1", "tok", submission, Ct);

        Assert.True(result.IsFailure);
        Assert.Equal(WhatsAppErrors.TemplateNameTaken.Code, result.Error.Code);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, """{"error":{"code":190,"message":"raw meta message never exposed"}}""", "190")]
    [InlineData(HttpStatusCode.InternalServerError, """{"unexpected":true}""", "http")]
    [InlineData(HttpStatusCode.BadGateway, "not-json", "invalid_response")]
    public async Task Send_failures_return_safe_meta_code_without_leaking_meta_message(HttpStatusCode status, string body, string expectedMetaCode)
    {
        using var handler = new StubHandler((_, _) => Task.FromResult(JsonResponse(status, body)));
        var client = CreateClient(handler);

        var result = await client.DeleteAsync("waba-1", "tok", "aviso", "91", Ct);

        Assert.True(result.IsFailure);
        Assert.Equal(WhatsAppErrors.NumberMetaRejectedCode, result.Error.Code);
        Assert.Equal(expectedMetaCode, result.Error.Metadata?["metaCode"]);
        Assert.DoesNotContain("raw meta message", result.Error.Description, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Network_and_timeout_exceptions_map_to_safe_meta_codes_while_caller_cancellation_propagates()
    {
        using (var networkHandler = new StubHandler((_, _) => throw new HttpRequestException("dns failed")))
        {
            var result = await CreateClient(networkHandler).DeleteAsync("waba-1", "tok", "aviso", "91", Ct);
            Assert.True(result.IsFailure);
            Assert.Equal("network", result.Error.Metadata?["metaCode"]);
        }

        using (var timeoutHandler = new StubHandler((_, _) => throw new TaskCanceledException("client timeout")))
        {
            var result = await CreateClient(timeoutHandler).DeleteAsync("waba-1", "tok", "aviso", "91", Ct);
            Assert.True(result.IsFailure);
            Assert.Equal("timeout", result.Error.Metadata?["metaCode"]);
        }

        using var cts = new CancellationTokenSource();
        cts.Cancel();
        using var cancelHandler = new StubHandler((_, token) => Task.FromCanceled<HttpResponseMessage>(token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            CreateClient(cancelHandler).DeleteAsync("waba-1", "tok", "aviso", "91", cts.Token));
    }

    /// <summary>
    /// KAN-16: lo que corta la resiliencia antes de que Meta conteste (su espera, su límite de pedidos o un circuito) vuelve
    /// como el 503 de Meta, igual que la espera del cliente, y no como una excepción que termina en un 500.
    /// </summary>
    [Theory]
    [InlineData("resilience-timeout", "timeout")]
    [InlineData("rate-limit", "unavailable")]
    [InlineData("circuit", "unavailable")]
    public async Task Resilience_rejections_map_to_safe_meta_codes(string rejection, string expectedMetaCode)
    {
        using var handler = new StubHandler((_, _) => throw (rejection switch
        {
            "resilience-timeout" => (ExecutionRejectedException)new TimeoutRejectedException(),
            "rate-limit" => new RateLimiterRejectedException(),
            _ => new BrokenCircuitException(),
        }));

        var result = await CreateClient(handler).DeleteAsync("waba-1", "tok", "aviso", "91", Ct);

        Assert.True(result.IsFailure);
        Assert.Equal(WhatsAppErrors.NumberMetaRejectedCode, result.Error.Code);
        Assert.Equal(expectedMetaCode, result.Error.Metadata?["metaCode"]);
    }

    /// <summary>
    /// KAN-16: el cliente que registra el módulo, sobre la resiliencia común de la app, espera los 30 s de su HttpClient. Una
    /// plantilla que Meta crea en 12 s llega bien, y una que pasa los 30 s vuelve como el 503 de Meta, sin repetir el POST.
    /// </summary>
    [Fact]
    public async Task Registered_client_waits_thirty_seconds_per_attempt_and_maps_the_resilience_timeout()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero));
        var delay = TimeSpan.FromSeconds(12);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = 0;
        using var handler = new StubHandler(async (_, token) =>
        {
            calls++;
            var waiting = Task.Delay(delay, clock, token);
            entered.TrySetResult();
            await waiting;
            return JsonResponse(HttpStatusCode.OK, """{"id":"555","status":"PENDING","category":"UTILITY"}""");
        });
        await using var provider = RegisteredClient(clock, handler);
        var client = provider.GetRequiredService<IWhatsAppTemplateClient>();
        var submission = new WhatsAppTemplateSubmission("aviso_lento", "es_AR", WhatsAppTemplateCategory.Utility, "Hola", [], null);

        var slow = client.CreateAsync("waba-1", "tok", submission, Ct);
        await entered.Task.WaitAsync(Ct);
        clock.Advance(delay);
        var created = await slow;

        Assert.True(created.IsSuccess);
        Assert.Equal(("555", 1), (created.Value.MetaTemplateId, calls));

        delay = TimeSpan.FromSeconds(31);
        entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var late = client.CreateAsync("waba-1", "tok", submission, Ct);
        await entered.Task.WaitAsync(Ct);
        clock.Advance(TimeSpan.FromSeconds(30));
        var timedOut = await late;

        Assert.True(timedOut.IsFailure);
        Assert.Equal((WhatsAppErrors.NumberMetaRejectedCode, "timeout", 2),
            (timedOut.Error.Code, timedOut.Error.Metadata?["metaCode"] as string, calls));
    }

    /// <summary>
    /// KAN-16: el circuito de la resiliencia sería uno solo para todas las organizaciones. Muchos 5xx de la cuenta de una no
    /// impiden que otra cree sus plantillas ni que el despacho de difusiones lea su límite.
    /// </summary>
    [Fact]
    public async Task Many_5xx_failures_on_one_account_do_not_block_another()
    {
        var calls = 0;
        using var handler = new StubHandler((request, _) =>
        {
            calls++;
            return Task.FromResult(request.RequestUri!.AbsolutePath.Contains("/waba-failing/", StringComparison.Ordinal)
                ? JsonResponse(HttpStatusCode.InternalServerError, """{"error":{"code":131000}}""")
                : JsonResponse(HttpStatusCode.OK, """{"id":"777","status":"PENDING","category":"UTILITY"}"""));
        });
        await using var provider = RegisteredClient(TimeProvider.System, handler);
        var client = provider.GetRequiredService<IWhatsAppTemplateClient>();
        var submission = new WhatsAppTemplateSubmission("aviso", "es_AR", WhatsAppTemplateCategory.Utility, "Hola", [], null);

        for (var index = 0; index < 120; index++)
        {
            var failed = await client.CreateAsync("waba-failing", "tok", submission, Ct);
            Assert.Equal("131000", failed.Error.Metadata?["metaCode"]);
        }
        var healthy = await client.CreateAsync("waba-healthy", "tok", submission, Ct);

        Assert.True(healthy.IsSuccess);
        Assert.Equal(("777", 121), (healthy.Value.MetaTemplateId, calls));
    }

    [Fact]
    public async Task Delete_requires_an_id_and_deletes_just_that_variant()
    {
        var calls = 0;
        using var handler = new StubHandler((request, _) =>
        {
            calls++;
            Assert.Equal(HttpMethod.Delete, request.Method);
            Assert.Equal("?name=aviso&hsm_id=91", request.RequestUri!.Query);
            return Task.FromResult(JsonResponse(HttpStatusCode.OK, """{"success":true}"""));
        });
        var client = CreateClient(handler);
        Assert.True((await client.DeleteAsync("waba-1", "tok", "aviso", "", Ct)).IsFailure);
        Assert.True((await client.DeleteAsync("waba-1", "tok", "aviso", "91", Ct)).IsSuccess);
        Assert.Equal(1, calls);
    }

    [Theory]
    [InlineData("""{}""")]
    [InlineData("""{"data":[{"id":"1","name":"","language":"es_AR"}]}""")]
    [InlineData("""{"data":[{"id":"1","name":"aviso !","language":"es_AR"}]}""")]
    [InlineData("""{"data":[{"id":"bad","name":"ok","language":"es_AR"}]}""")]
    [InlineData("""{"data":[],"paging":{"next":"more"}}""")]
    [InlineData("""{"data":[],"paging":{"next":"more","cursors":{"after":"another"}}}""")]
    public async Task Incomplete_accounts_are_never_returned_as_complete(string response)
    {
        using var handler = new StubHandler((_, _) => Task.FromResult(JsonResponse(HttpStatusCode.OK, response)));
        var result = await CreateClient(handler).ListAsync("waba-1", "tok", Ct);
        Assert.True(result.IsFailure);
    }

    [Fact]
    public async Task ListAsync_follows_cursor_pagination_with_valid_variants()
    {
        var calls = new List<string>();
        using var handler = new StubHandler((request, _) =>
        {
            var uri = request.RequestUri!.ToString();
            calls.Add(uri);
            return Task.FromResult(calls.Count == 1
                ? JsonResponse(HttpStatusCode.OK, """
                    {
                      "data": [
                        {"id":"101","name":"primera","language":"es_AR","status":"APPROVED","category":"UTILITY"}
                      ],
                      "paging": {"cursors":{"after":"cursor-2"},"next":"https://graph.facebook.com/next"}
                    }
                    """)
                : JsonResponse(HttpStatusCode.OK, """
                    {
                      "data": [
                        {"id":"102","name":"segunda","language":"en_US","status":"REJECTED","category":"MARKETING","rejected_reason":"PROMOTIONAL"}
                      ],
                      "paging": {"cursors":{"after":"ignored-without-next"}}
                    }
                    """));
        });

        var result = await CreateClient(handler).ListAsync("waba-1", "tok", Ct);

        Assert.True(result.IsSuccess);
        Assert.Equal(2, calls.Count);
        Assert.Contains("after=cursor-2", calls[1], StringComparison.Ordinal);
        Assert.Equal(2, result.Value.Count);
        Assert.Equal(("101", "primera", WhatsAppTemplateStatus.Approved), (result.Value[0].MetaTemplateId, result.Value[0].MetaName, result.Value[0].Status));
        Assert.Equal(("102", "segunda", WhatsAppTemplateStatus.Rejected), (result.Value[1].MetaTemplateId, result.Value[1].MetaName, result.Value[1].Status));
    }

    [Theory]
    [InlineData("TIER_UNLIMITED", null)]
    [InlineData("TIER_100K", 100_000)]
    [InlineData("TIER_10K", 10_000)]
    [InlineData("TIER_2K", 2_000)]
    [InlineData("TIER_1K", 1_000)]
    [InlineData("TIER_UNKNOWN", 250)]
    public async Task GetMessagingLimitAsync_maps_meta_tier_to_daily_cap(string tier, int? expected)
    {
        using var handler = new StubHandler((_, _) => Task.FromResult(JsonResponse(HttpStatusCode.OK,
            $$"""{"whatsapp_business_manager_messaging_limit":"{{tier}}"}""")));

        var result = await CreateClient(handler).GetMessagingLimitAsync("phone-1", "tok", Ct);

        Assert.True(result.IsSuccess);
        Assert.Equal(expected, result.Value);
    }

    private static WhatsAppTemplateClient CreateClient(HttpMessageHandler handler, string? appId = null, bool enableDocumentTemplates = true)
    {
        var http = new HttpClient(handler) { BaseAddress = new Uri("https://graph.facebook.com/") };
        return new WhatsAppTemplateClient(http, Options.Create(new WhatsAppOptions
        {
            GraphApiVersion = "v23.0",
            AppId = appId,
            EnableDocumentTemplateCreation = enableDocumentTemplates,
        }));
    }

    /// <summary>El cliente como lo registra el módulo, sobre la resiliencia común de ServiceDefaults, con Meta simulado.</summary>
    private static ServiceProvider RegisteredClient(TimeProvider clock, HttpMessageHandler handler)
    {
        var services = new ServiceCollection();
        services.AddSingleton(clock);
        services.AddLogging();
        services.ConfigureHttpClientDefaults(builder => builder.AddStandardResilienceHandler());
        services.AddWhatsAppModule(new ConfigurationBuilder().Build());
        services.AddHttpClient<IWhatsAppTemplateClient, WhatsAppTemplateClient>().ConfigurePrimaryHttpMessageHandler(() => handler);
        return services.BuildServiceProvider();
    }

    private static HttpResponseMessage JsonResponse(HttpStatusCode status, string json) =>
        new(status) { Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json") };

    private sealed class StubHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            respond(request, cancellationToken);
    }
}

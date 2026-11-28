using System.Net;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp;
using Microsoft.Extensions.Options;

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

        var result = await client.DeleteAsync("waba-1", "tok", "aviso", Ct);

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
            var result = await CreateClient(networkHandler).DeleteAsync("waba-1", "tok", "aviso", Ct);
            Assert.True(result.IsFailure);
            Assert.Equal("network", result.Error.Metadata?["metaCode"]);
        }

        using (var timeoutHandler = new StubHandler((_, _) => throw new TaskCanceledException("client timeout")))
        {
            var result = await CreateClient(timeoutHandler).DeleteAsync("waba-1", "tok", "aviso", Ct);
            Assert.True(result.IsFailure);
            Assert.Equal("timeout", result.Error.Metadata?["metaCode"]);
        }

        using var cts = new CancellationTokenSource();
        cts.Cancel();
        using var cancelHandler = new StubHandler((_, token) => Task.FromCanceled<HttpResponseMessage>(token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            CreateClient(cancelHandler).DeleteAsync("waba-1", "tok", "aviso", cts.Token));
    }

    [Fact]
    public async Task ListAsync_follows_cursor_pagination_and_filters_invalid_items()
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
                        {"id":"101","name":"primera","language":"es_AR","status":"APPROVED","category":"UTILITY"},
                        {"id":"bad","name":"","language":"es_AR","status":"APPROVED","category":"UTILITY"}
                      ],
                      "paging": {"cursors":{"after":"cursor-2"},"next":"https://graph.facebook.com/next"}
                    }
                    """)
                : JsonResponse(HttpStatusCode.OK, """
                    {
                      "data": [
                        {"id":"not-digits","name":"segunda","language":"en_US","status":"REJECTED","category":"MARKETING","rejected_reason":"PROMOTIONAL"}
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
        Assert.Equal(((string?)null, "segunda", WhatsAppTemplateStatus.Rejected), (result.Value[1].MetaTemplateId, result.Value[1].MetaName, result.Value[1].Status));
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

    private static WhatsAppTemplateClient CreateClient(HttpMessageHandler handler)
    {
        var http = new HttpClient(handler) { BaseAddress = new Uri("https://graph.facebook.com/") };
        return new WhatsAppTemplateClient(http, Options.Create(new WhatsAppOptions { GraphApiVersion = "v23.0" }));
    }

    private static HttpResponseMessage JsonResponse(HttpStatusCode status, string json) =>
        new(status) { Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json") };

    private sealed class StubHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            respond(request, cancellationToken);
    }
}

using System.Net;
using System.Text;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>
/// Pruebas unitarias de <see cref="WhatsAppGraphClient"/> sobre <see cref="WhatsAppMetaGraphClient"/> y
/// <see cref="WhatsAppMetaJson"/>: flujo completo de alta embebida, coexistencia, canje vencido (código 100),
/// verificación de medio de pago y fallas de red, timeout y JSON inválido.
/// </summary>
public sealed class WhatsAppGraphClientTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task CompleteSignupAsync_fails_with_configuration_when_app_credentials_are_missing()
    {
        var calls = 0;
        using var handler = new StubHandler((_, _) => { calls++; return Task.FromResult(JsonResponse(HttpStatusCode.OK, "{}")); });
        var client = CreateClient(handler, appId: "", appSecret: "");

        var result = await client.CompleteSignupAsync(new WhatsAppSignupInput("code-1", "phone-1", "waba-1", false), Ct);

        Assert.True(result.IsFailure);
        Assert.Equal("configuration", result.Error.Metadata?["metaCode"]);
        Assert.Equal(0, calls);
    }

    [Fact]
    public async Task CompleteSignupAsync_maps_code_100_on_exchange_to_NumberSignupExpired()
    {
        using var handler = new StubHandler((_, _) => Task.FromResult(JsonResponse(HttpStatusCode.BadRequest,
            """{"error":{"code":100,"message":"code expired"}}""")));
        var client = CreateClient(handler);

        var result = await client.CompleteSignupAsync(new WhatsAppSignupInput("expired", "phone-1", "waba-1", false), Ct);

        Assert.True(result.IsFailure);
        Assert.Equal(WhatsAppErrors.NumberSignupExpired.Code, result.Error.Code);
    }

    [Fact]
    public async Task CompleteSignupAsync_completes_standard_flow_resolving_phone_and_registering_pin()
    {
        var requests = new List<(HttpMethod Method, string PathAndQuery, string? Auth)>();
        using var handler = new StubHandler((request, _) =>
        {
            var path = request.RequestUri!.PathAndQuery;
            requests.Add((request.Method, path, request.Headers.Authorization?.ToString()));
            if (path.Contains("/oauth/access_token", StringComparison.Ordinal))
                return Task.FromResult(JsonResponse(HttpStatusCode.OK, """{"access_token":"meta-token-1"}"""));
            if (path.EndsWith("/subscribed_apps", StringComparison.Ordinal))
                return Task.FromResult(JsonResponse(HttpStatusCode.OK, """{"success":true}"""));
            if (path.Contains("/phone_numbers?", StringComparison.Ordinal))
                return Task.FromResult(JsonResponse(HttpStatusCode.OK, """{"data":[{"id":"phone-resolved"}]}"""));
            if (path.EndsWith("/register", StringComparison.Ordinal))
                return Task.FromResult(JsonResponse(HttpStatusCode.OK, """{"success":true}"""));
            if (path.Contains("fields=display_phone_number", StringComparison.Ordinal))
                return Task.FromResult(JsonResponse(HttpStatusCode.OK, """{"display_phone_number":"+54 9 11 5555-1234","verified_name":"Acme"}"""));
            if (path.Contains("fields=primary_funding_id", StringComparison.Ordinal))
                return Task.FromResult(JsonResponse(HttpStatusCode.OK, """{"primary_funding_id":"fund-1"}"""));
            return Task.FromResult(JsonResponse(HttpStatusCode.NotFound, "{}"));
        });

        var result = await CreateClient(handler).CompleteSignupAsync(new WhatsAppSignupInput("auth-code", null, "waba-1", Coexistence: false), Ct);

        Assert.True(result.IsSuccess);
        Assert.Equal("phone-resolved", result.Value.PhoneNumberId);
        Assert.Equal("meta-token-1", result.Value.Token);
        Assert.NotNull(result.Value.Pin);
        Assert.Equal(6, result.Value.Pin.Length);
        Assert.True(result.Value.Pin.All(char.IsAsciiDigit));
        Assert.Equal("+5491155551234", result.Value.DisplayNumber.Value);
        Assert.Equal("Acme", result.Value.VerifiedName);
        Assert.True(result.Value.HasPayment);
        Assert.Null(requests[0].Auth);
        Assert.All(requests.Skip(1), req => Assert.Equal("Bearer meta-token-1", req.Auth));
    }

    [Fact]
    public async Task CompleteSignupAsync_in_coexistence_skips_register_and_returns_null_pin()
    {
        var paths = new List<string>();
        using var handler = new StubHandler((request, _) =>
        {
            var path = request.RequestUri!.PathAndQuery;
            paths.Add(path);
            if (path.Contains("/oauth/access_token", StringComparison.Ordinal))
                return Task.FromResult(JsonResponse(HttpStatusCode.OK, """{"access_token":"tok"}"""));
            if (path.EndsWith("/subscribed_apps", StringComparison.Ordinal))
                return Task.FromResult(JsonResponse(HttpStatusCode.OK, """{"success":true}"""));
            if (path.Contains("fields=display_phone_number", StringComparison.Ordinal))
                return Task.FromResult(JsonResponse(HttpStatusCode.OK, """{"display_phone_number":"5491155551234"}"""));
            if (path.Contains("fields=primary_funding_id", StringComparison.Ordinal))
                return Task.FromResult(JsonResponse(HttpStatusCode.OK, """{}"""));
            return Task.FromResult(JsonResponse(HttpStatusCode.NotFound, "{}"));
        });

        var result = await CreateClient(handler).CompleteSignupAsync(new WhatsAppSignupInput("code", "phone-1", "waba-1", Coexistence: true), Ct);

        Assert.True(result.IsSuccess);
        Assert.Null(result.Value.Pin);
        Assert.False(result.Value.HasPayment);
        Assert.DoesNotContain(paths, path => path.EndsWith("/register", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(HttpStatusCode.OK, """{"primary_funding_id":"fund-9"}""", true, null)]
    [InlineData(HttpStatusCode.OK, """{"timezone_id":"1"}""", false, null)]
    [InlineData(HttpStatusCode.Unauthorized, """{"error":{"code":190,"message":"secret"}}""", false, "190")]
    [InlineData(HttpStatusCode.BadGateway, "invalid-json", false, "invalid_response")]
    public async Task HasPaymentAsync_reads_funding_id_and_maps_meta_errors(HttpStatusCode status, string body, bool expected, string? errorCode)
    {
        using var handler = new StubHandler((_, _) => Task.FromResult(JsonResponse(status, body)));

        var result = await CreateClient(handler).HasPaymentAsync("waba-1", "tok", Ct);

        if (errorCode is null)
        {
            Assert.True(result.IsSuccess);
            Assert.Equal(expected, result.Value);
        }
        else
        {
            Assert.True(result.IsFailure);
            Assert.Equal(errorCode, result.Error.Metadata?["metaCode"]);
        }
    }

    [Fact]
    public async Task HasPaymentAsync_maps_network_and_timeout_errors()
    {
        using (var network = new StubHandler((_, _) => throw new HttpRequestException("offline")))
        {
            var result = await CreateClient(network).HasPaymentAsync("waba-1", "tok", Ct);
            Assert.True(result.IsFailure);
            Assert.Equal("network", result.Error.Metadata?["metaCode"]);
        }

        using (var timeout = new StubHandler((_, _) => throw new TaskCanceledException("timeout")))
        {
            var result = await CreateClient(timeout).HasPaymentAsync("waba-1", "tok", Ct);
            Assert.True(result.IsFailure);
            Assert.Equal("timeout", result.Error.Metadata?["metaCode"]);
        }
    }

    private static WhatsAppGraphClient CreateClient(HttpMessageHandler handler, string appId = "app-1", string appSecret = "secret-1")
    {
        var http = new HttpClient(handler) { BaseAddress = new Uri("https://graph.facebook.com/") };
        return new WhatsAppGraphClient(http, Options.Create(new WhatsAppOptions
        {
            GraphApiVersion = "v23.0",
            AppId = appId,
            AppSecret = appSecret,
        }));
    }

    private static HttpResponseMessage JsonResponse(HttpStatusCode status, string json) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private sealed class StubHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            respond(request, cancellationToken);
    }
}

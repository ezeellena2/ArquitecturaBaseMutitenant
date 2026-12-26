using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using ArquitecturaBaseMultitenant.Api.Tenancy;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.WebUtilities;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;

/// <summary>
/// Una sesión como la de la pantalla: un cliente con su token de acceso, el token de renovación y la revisión que trae el de
/// identidad (E10-H, K1). Se entra con la cookie del navegador, así una persona puede tener a la vez una sesión vieja y una nueva.
/// </summary>
internal sealed record EnteredSession(HttpClient Client, string RefreshToken, string? TenantRevision)
{
    private const string Callback = "https://localhost:5174/auth/callback";
    private const string Verifier = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789-._~";

    internal static async Task<EnteredSession> EnterAsync(WebApplicationFactory<Program> host, HttpClient browser, string access,
        Guid? tenantId, CancellationToken ct)
    {
        using var authorized = await browser.GetAsync(QueryHelpers.AddQueryString("/connect/authorize", new Dictionary<string, string?>
        {
            ["client_id"] = "web",
            ["response_type"] = "code",
            ["redirect_uri"] = Callback,
            ["scope"] = "openid profile email api offline_access",
            ["access"] = access,
            ["tenant"] = tenantId?.ToString("D"),
            ["code_challenge_method"] = "S256",
            ["code_challenge"] = WebEncoders.Base64UrlEncode(SHA256.HashData(Encoding.ASCII.GetBytes(Verifier))),
        }), ct);
        Assert.Equal(HttpStatusCode.Redirect, authorized.StatusCode);
        var code = QueryHelpers.ParseQuery(authorized.Headers.Location!.Query)["code"].ToString();
        Assert.NotEmpty(code);
        return await ExchangeAsync(host, new()
        {
            ["grant_type"] = "authorization_code",
            ["code"] = code,
            ["redirect_uri"] = Callback,
            ["code_verifier"] = Verifier,
        }, ct);
    }

    internal Task<EnteredSession> RenewAsync(WebApplicationFactory<Program> host, CancellationToken ct) =>
        ExchangeAsync(host, new() { ["grant_type"] = "refresh_token", ["refresh_token"] = RefreshToken }, ct);

    private static async Task<EnteredSession> ExchangeAsync(WebApplicationFactory<Program> host, Dictionary<string, string> form,
        CancellationToken ct)
    {
        form["client_id"] = "web";
        var client = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        using var response = await client.PostAsync("/connect/token", new FormUrlEncodedContent(form), ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var tokens = (await response.Content.ReadFromJsonAsync<JsonObject>(ct))!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokens["access_token"]!.GetValue<string>());
        var claims = JsonNode.Parse(WebEncoders.Base64UrlDecode(tokens["id_token"]!.GetValue<string>().Split('.')[1]))!;
        return new EnteredSession(client, tokens["refresh_token"]!.GetValue<string>(),
            claims[TenantClaimTypes.TenantRevision]?.GetValue<string>());
    }

    public override string ToString() => nameof(EnteredSession);
}

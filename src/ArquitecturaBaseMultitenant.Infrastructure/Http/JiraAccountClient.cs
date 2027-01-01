using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Platform;
using ArquitecturaBaseMultitenant.Domain.Settings;

namespace ArquitecturaBaseMultitenant.Infrastructure.Http;

/// <summary>Consulta la identidad de la cuenta técnica en la API del sitio. No accede a proyectos, ni devuelve el cuerpo de un error.</summary>
internal sealed class JiraAccountClient(IHttpClientFactory clients) : IJiraAccountClient
{
    internal const string Name = "PlatformJira";

    public async Task<string?> IdentifyAsync(string site, string email, string apiKey, CancellationToken ct)
    {
        if (PlatformJiraConnection.NormalizeSite(site) is not { } origin) return null;
        using var http = clients.CreateClient(Name);
        var api = await JiraApiResolver.ResolveAsync(http, new Uri(origin), email, ct);
        if (api is null) return null;
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(api, "rest/api/3/myself"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{email}:{apiKey}")));
        try
        {
            using var response = await http.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode) return null;
            var account = await response.Content.ReadFromJsonAsync<Account>(cancellationToken: ct);
            return account is { Active: true } && !string.IsNullOrWhiteSpace(account.AccountId) ? account.AccountId : null;
        }
        catch (Exception error) when (!ct.IsCancellationRequested && error is HttpRequestException or OperationCanceledException or JsonException or NotSupportedException)
        {
            return null;
        }
    }

    private sealed record Account(string? AccountId, bool Active);
}

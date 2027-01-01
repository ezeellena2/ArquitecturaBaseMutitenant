using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Domain.Settings;

namespace ArquitecturaBaseMultitenant.Infrastructure.Http;

/// <summary>Descubre sin credenciales la nube del sitio canónico. La respuesta solo aporta un identificador, nunca la dirección de destino.</summary>
internal static class JiraApiResolver
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { AllowDuplicateProperties = false };

    public static async Task<Uri?> ResolveAsync(HttpClient http, Uri site, string email, CancellationToken ct)
    {
        if (!email.EndsWith("@serviceaccount.atlassian.com", StringComparison.OrdinalIgnoreCase)) return site;
        if (PlatformJiraConnection.NormalizeSite(site.OriginalString) is not { } origin) return null;

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(origin + "/_edge/tenant_info"));
            using var response = await http.SendAsync(request, ct);
            if (response.StatusCode != HttpStatusCode.OK) return null;
            var tenant = await response.Content.ReadFromJsonAsync<SiteInfo>(Json, ct);
            if (!Guid.TryParseExact(tenant?.CloudId, "D", out var id) || id == Guid.Empty) return null;
            return new Uri($"https://api.atlassian.com/ex/jira/{id:D}/");
        }
        catch (Exception error) when (error is JsonException or NotSupportedException || ExternalHttpFailureClassifier.TryClassify(error, ct, out _))
        {
            return null;
        }
    }

    private sealed record SiteInfo(string? CloudId);
}

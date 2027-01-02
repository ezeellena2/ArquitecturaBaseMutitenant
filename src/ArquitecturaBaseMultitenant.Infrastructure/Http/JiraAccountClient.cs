using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Platform;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Domain.Settings;

namespace ArquitecturaBaseMultitenant.Infrastructure.Http;

/// <summary>
/// Consulta la identidad de la cuenta técnica y sus permisos propios en la misma API, una vez cada una. No lee pedidos, no
/// escribe ni devuelve el cuerpo de un error. Jira contesta los permisos también a un anónimo: por eso van después de la identidad.
/// </summary>
internal sealed class JiraAccountClient(IHttpClientFactory clients, IEnumerable<IJiraProjectSource> projects) : IJiraAccountClient
{
    internal const string Name = "PlatformJira";

    private const string Permissions = "BROWSE_PROJECTS,CREATE_ISSUES,ADD_COMMENTS,TRANSITION_ISSUES";
    // Los permisos solo informan. Una demora no puede hacer perder una identidad ya confirmada.
    private static readonly TimeSpan PermissionsDeadline = TimeSpan.FromSeconds(5);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { AllowDuplicateProperties = false };

    public async Task<JiraAccountCheck> CheckAsync(JiraAccountProbe probe, CancellationToken ct)
    {
        if (PlatformJiraConnection.NormalizeSite(probe.Site) is not { } origin) return JiraAccountCheck.Rejected;
        using var http = clients.CreateClient(Name);
        var api = await JiraApiResolver.ResolveAsync(http, new Uri(origin), probe.Email.Value, ct);
        if (api is null) return JiraAccountCheck.Rejected;
        var credential = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{probe.Email.Value}:{probe.ApiKey}")));
        var account = await ReadAsync<Account>(http, new Uri(api, "rest/api/3/myself"), credential, ct, ct);
        if (account is not { Active: true } || string.IsNullOrWhiteSpace(account.AccountId)) return JiraAccountCheck.Rejected;
        if (ResolveProject() is not { } project || (probe.ExpectedAccountId is not null && probe.ExpectedAccountId != account.AccountId))
            return new(account.AccountId, null);
        var path = $"rest/api/3/mypermissions?projectKey={Uri.EscapeDataString(project)}&permissions={Permissions}";
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(PermissionsDeadline);
        var own = await ReadAsync<OwnPermissions>(http, new Uri(api, path), credential, limit.Token, ct);
        return new(account.AccountId, own?.ToResponse() ?? JiraPermissionsResponse.Unknown);
    }

    /// <summary>Con más de un proyecto distinto no se elige uno: los permisos quedan sin comprobar.</summary>
    private string? ResolveProject()
    {
        var keys = projects.Select(source => source.ProjectKey).Where(key => !string.IsNullOrWhiteSpace(key)).Distinct(StringComparer.Ordinal).Take(2).ToArray();
        return keys.Length == 1 ? keys[0] : null;
    }

    private static async Task<T?> ReadAsync<T>(HttpClient http, Uri address, AuthenticationHeaderValue credential,
        CancellationToken limit, CancellationToken ct) where T : class
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, address);
        request.Headers.Authorization = credential;
        try
        {
            using var response = await http.SendAsync(request, limit);
            return response.StatusCode == HttpStatusCode.OK ? await response.Content.ReadFromJsonAsync<T>(Json, limit) : null;
        }
        catch (Exception error) when (!ct.IsCancellationRequested && error is HttpRequestException or OperationCanceledException or JsonException or NotSupportedException)
        {
            return null;
        }
    }

    private sealed record Account(string? AccountId, bool Active);

    private sealed record Grant(bool? HavePermission);

    private sealed record OwnPermissions(Dictionary<string, Grant?>? Permissions)
    {
        /// <summary>Solo es concluyente si Jira contestó los cuatro.</summary>
        public JiraPermissionsResponse? ToResponse() =>
            Read("BROWSE_PROJECTS") is { } browse && Read("CREATE_ISSUES") is { } create
            && Read("ADD_COMMENTS") is { } comment && Read("TRANSITION_ISSUES") is { } transition
                ? new(true, browse, create, comment, transition) : null;

        private bool? Read(string key) => Permissions?.GetValueOrDefault(key)?.HavePermission;
    }
}

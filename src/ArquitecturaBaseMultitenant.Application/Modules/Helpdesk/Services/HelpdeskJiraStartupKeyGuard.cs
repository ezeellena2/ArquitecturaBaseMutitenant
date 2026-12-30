using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Platform;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Configuration;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>Protege la credencial anterior de Soporte mientras convive con la conexión de Plataforma.</summary>
internal sealed class HelpdeskJiraStartupKeyGuard(IOptions<HelpdeskOptions> options) : IJiraStartupKeyGuard
{
    public bool ContainsKey(string reason)
    {
        var key = options.Value.Jira.ApiToken;
        return !string.IsNullOrWhiteSpace(key) && reason.Contains(key, StringComparison.Ordinal);
    }
}

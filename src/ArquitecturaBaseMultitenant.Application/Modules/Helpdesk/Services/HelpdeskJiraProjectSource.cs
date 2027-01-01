using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Platform;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Configuration;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>El proyecto donde Soporte crea y sigue los pedidos, según la configuración del despliegue.</summary>
internal sealed class HelpdeskJiraProjectSource(IOptions<HelpdeskOptions> options) : IJiraProjectSource
{
    public string? ProjectKey => options.Value.Jira.ProjectKey;
}

using System.Resources;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Resources;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>Identifica la pantalla de alta sin exponer datos del pedido ni permitir ejecución desde el chat.</summary>
internal sealed class HelpdeskScreenSource : IAssistantScreenSource
{
    internal const string CreateKey = "business.helpdesk.new";
    public ResourceManager Texts => HelpdeskTexts.ResourceManager;
    public IReadOnlyList<AssistantScreen> Screens =>
    [
        new(CreateKey, Access.Business, "/org/soporte/nuevo")
        {
            Module = HelpdeskFeature.Key,
            Permissions = [Permissions.Helpdesk.Request],
            HelpTopics = ["helpdesk.new"],
        },
    ];
}

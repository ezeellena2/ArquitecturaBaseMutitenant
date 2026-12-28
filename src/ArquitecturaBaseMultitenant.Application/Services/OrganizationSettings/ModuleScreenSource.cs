using System.Resources;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Services.OrganizationSettings;

/// <summary>El ícono de Módulos usa el permiso de cada página. Los cuadros no exponen un registro de la pantalla.</summary>
internal sealed class ModuleScreenSource : IAssistantScreenSource
{
    public ResourceManager Texts => CapabilityTexts.ResourceManager;

    public IReadOnlyList<AssistantScreen> Screens { get; } =
    [
        new("business.modules", Access.Business, "/org/modulos")
        {
            Permissions = [Permissions.Modules.Read],
            HelpTopics = ["modules.organization"],
        },
        new("platform.modules", Access.Platform, "/plataforma/modulos")
        {
            Permissions = [PlatformPermissions.Modules.Read],
            HelpTopics = ["modules.platform"],
        },
        new("platform.modules.requests", Access.Platform, "/plataforma/modulos/pedidos")
        {
            Permissions = [PlatformPermissions.Modules.Read],
            HelpTopics = ["modules.platform"],
        },
    ];
}

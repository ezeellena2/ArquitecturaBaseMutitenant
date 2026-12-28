using System.Resources;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Resources;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Capabilities;

/// <summary>Declara las pantallas de configuración y uso del Asistente para el ícono contextual.</summary>
internal sealed class AssistantScreenSource : IAssistantScreenSource
{
    public ResourceManager Texts => AssistantTexts.ResourceManager;

    public IReadOnlyList<AssistantScreen> Screens { get; } =
    [
        new("business.assistant.settings", Access.Business, "/org/asistente/configuracion")
        {
            Permissions = [Permissions.Assistant.Configure],
            Module = "assistant",
            HelpTopics = ["assistant.configure"],
        },
        new("business.assistant.usage", Access.Business, "/org/asistente/uso")
        {
            Permissions = [Permissions.Assistant.Configure],
            Module = "assistant",
            HelpTopics = ["assistant.configure"],
        },
        new("platform.assistant.settings", Access.Platform, "/plataforma/asistente/configuracion")
        {
            Permissions = [PlatformPermissions.Assistant.Configure],
            HelpTopics = ["assistant.platform"],
        },
        new("platform.assistant.usage", Access.Platform, "/plataforma/asistente/uso")
        {
            Permissions = [PlatformPermissions.Assistant.Read],
            HelpTopics = ["assistant.platform"],
        },
    ];
}

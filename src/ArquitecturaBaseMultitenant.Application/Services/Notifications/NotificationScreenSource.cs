using System.Resources;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Services.Notifications;

/// <summary>Declara las pantallas de «Avisos» en los tres accesos para el ícono del Asistente.</summary>
internal sealed class NotificationScreenSource : IAssistantScreenSource
{
    public ResourceManager Texts => CapabilityTexts.ResourceManager;

    public IReadOnlyList<AssistantScreen> Screens { get; } =
    [
        new("personal.notices", Access.Consumer, "/avisos") { HelpTopics = ["identity.notices"] },
        new("business.notices", Access.Business, "/avisos") { HelpTopics = ["identity.notices"] },
        new("platform.notices", Access.Platform, "/plataforma/avisos") { HelpTopics = ["identity.notices"] },
    ];
}

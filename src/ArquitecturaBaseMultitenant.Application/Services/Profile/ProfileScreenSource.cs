using System.Resources;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Services.Profile;

/// <summary>Declara las pantallas de cuenta personal y menú «Más» donde aparece el ícono del Asistente.</summary>
internal sealed class ProfileScreenSource : IAssistantScreenSource
{
    public ResourceManager Texts => CapabilityTexts.ResourceManager;

    public IReadOnlyList<AssistantScreen> Screens { get; } =
    [
        new("personal.account", Access.Consumer, "/cuenta") { HelpTopics = ["personal.account", "identity.signin", "personal.dataExport"] },
        new("business.account", Access.Business, "/cuenta") { HelpTopics = ["personal.account", "identity.signin", "business.dataExport"] },
        new("platform.account", Access.Platform, "/cuenta") { HelpTopics = ["personal.account", "identity.signin"] },
        new("personal.more", Access.Consumer, "/mas"),
        new("business.more", Access.Business, "/mas"),
    ];
}

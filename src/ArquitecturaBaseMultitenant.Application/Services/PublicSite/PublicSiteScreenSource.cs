using System.Resources;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Services.PublicSite;

/// <summary>Declara la pantalla de Página pública de la organización para el ícono del Asistente.</summary>
internal sealed class PublicSiteScreenSource : IAssistantScreenSource
{
    public ResourceManager Texts => CapabilityTexts.ResourceManager;

    public IReadOnlyList<AssistantScreen> Screens { get; } =
    [
        new("business.public-page", Access.Business, "/org/pagina")
        {
            Permissions = [Permissions.PublicPage.Manage],
            HelpTopics = ["business.publicpage"],
        },
    ];
}

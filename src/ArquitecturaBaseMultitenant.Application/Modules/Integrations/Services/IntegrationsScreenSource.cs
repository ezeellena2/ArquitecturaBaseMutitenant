using System.Resources;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Resources;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Integrations;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Integrations.Services;

/// <summary>Declara las pantallas de Integraciones de la organización para el ícono del Asistente.</summary>
internal sealed class IntegrationsScreenSource : IAssistantScreenSource
{
    public ResourceManager Texts => IntegrationsTexts.ResourceManager;

    public IReadOnlyList<AssistantScreen> Screens { get; } =
    [
        new("business.integrations", Access.Business, "/org/configuracion/integraciones")
        {
            Permissions = [Permissions.Integrations.Manage],
            Module = IntegrationsFeature.Key,
            HelpTopics = ["integrations.list"],
        },
        new("business.integrations.new", Access.Business, "/org/configuracion/integraciones/nueva")
        {
            Permissions = [Permissions.Integrations.Manage],
            Module = IntegrationsFeature.Key,
            HelpTopics = ["integrations.new"],
        },
        new("business.integrations.connect", Access.Business, "/org/configuracion/integraciones/conectar")
        {
            Permissions = [Permissions.Integrations.Manage],
            Module = IntegrationsFeature.Key,
            HelpTopics = ["integrations.connect"],
        },
        new("business.integrations.detail", Access.Business, "/org/configuracion/integraciones/{id}")
        {
            Permissions = [Permissions.Integrations.Manage],
            Module = IntegrationsFeature.Key,
            HelpTopics = ["integrations.detail"],
        },
    ];
}

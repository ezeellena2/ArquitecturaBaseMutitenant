using System.Resources;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Services.OrganizationSettings;

/// <summary>Declara la pantalla de Configuración de la organización para el ícono del Asistente.</summary>
internal sealed class OrganizationSettingsScreenSource : IAssistantScreenSource
{
    public ResourceManager Texts => CapabilityTexts.ResourceManager;

    public IReadOnlyList<AssistantScreen> Screens { get; } =
    [
        new("business.settings", Access.Business, "/org/configuracion")
        {
            // La pantalla también la abre quien solo administra integraciones, que están en ella.
            AnyOfPermissions = [Permissions.Settings.Read, Permissions.Integrations.Manage],
            HelpTopics = ["business.settings", "business.connections"],
        },
    ];
}

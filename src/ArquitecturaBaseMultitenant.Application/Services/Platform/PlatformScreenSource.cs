using System.Resources;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Services.Platform;

/// <summary>Declara las pantallas privadas del backoffice de Plataforma para el ícono del Asistente.</summary>
internal sealed class PlatformScreenSource : IAssistantScreenSource
{
    public ResourceManager Texts => CapabilityTexts.ResourceManager;

    public IReadOnlyList<AssistantScreen> Screens { get; } =
    [
        new("platform.organizations", Access.Platform, "/plataforma/organizaciones")
        {
            Permissions = [PlatformPermissions.Tenants.Read],
            HelpTopics = ["platform.organizations"],
        },
        new("platform.organizations.detail", Access.Platform, "/plataforma/organizaciones/{id}")
        {
            Permissions = [PlatformPermissions.Tenants.Read],
            Record = new("organization", PlatformOrganizationReadSource.Organization, 1, "organizationId"),
            HelpTopics = ["platform.organizations"],
        },
        new("platform.accounts", Access.Platform, "/plataforma/cuentas")
        {
            Permissions = [PlatformPermissions.Accounts.Read],
            HelpTopics = ["platform.accounts"],
        },
        new("platform.accounts.detail", Access.Platform, "/plataforma/cuentas/{id}")
        {
            Permissions = [PlatformPermissions.Accounts.Read],
            Record = new("account", PlatformAccountReadSource.Account, 1, "accountId"),
            HelpTopics = ["platform.accounts"],
        },
        new("platform.recoveries", Access.Platform, "/plataforma/recuperaciones")
        {
            Permissions = [PlatformPermissions.Recoveries.Manage],
            HelpTopics = ["platform.recoveries"],
        },
        new("platform.legal", Access.Platform, "/plataforma/legales")
        {
            Permissions = [PlatformPermissions.Legal.Manage],
            HelpTopics = ["platform.legal"],
        },
        new("platform.legal.new", Access.Platform, "/plataforma/legales/nueva")
        {
            Permissions = [PlatformPermissions.Legal.Manage],
            HelpTopics = ["platform.legal"],
        },
        new("platform.audit", Access.Platform, "/plataforma/auditoria")
        {
            Permissions = [PlatformPermissions.Audit.Read],
            HelpTopics = ["platform.audit"],
        },
        new("platform.settings", Access.Platform, "/plataforma/configuracion")
        {
            Permissions = [PlatformPermissions.Settings.Read],
            HelpTopics = ["platform.settings.view", "platform.settings"],
        },
        new("platform.more", Access.Platform, "/plataforma/mas") { HelpTopics = ["identity.more"] },
    ];
}

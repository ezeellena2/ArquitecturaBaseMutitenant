using System.Resources;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Resources;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>Las fichas releen solo el resumen autorizado del pedido, sin texto ni adjuntos.</summary>
internal sealed class HelpdeskScreenSource : IAssistantScreenSource
{
    internal const string CreateKey = "business.helpdesk.new";
    public ResourceManager Texts => HelpdeskTexts.ResourceManager;
    public IReadOnlyList<AssistantScreen> Screens =>
    [
        new("business.helpdesk", Access.Business, "/org/soporte")
        {
            Module = HelpdeskFeature.Key,
            AnyOfPermissions = [Permissions.Helpdesk.Request, Permissions.Helpdesk.ReadAll],
            HelpTopics = ["helpdesk.requests"],
        },
        new(CreateKey, Access.Business, "/org/soporte/nuevo")
        {
            Module = HelpdeskFeature.Key,
            Permissions = [Permissions.Helpdesk.Request],
            HelpTopics = ["helpdesk.new"],
        },
        new("business.helpdesk.noticePreferences", Access.Business, "/org/avisos/preferencias")
        {
            Module = HelpdeskFeature.Key,
            Permissions = [Permissions.Helpdesk.Request],
            HelpTopics = ["helpdesk.requests"],
        },
        new("business.helpdesk.detail", Access.Business, "/org/soporte/{id}")
        {
            Record = new("helpdeskRequest", HelpdeskReadSource.Detail, 1, "id") { RequiredPermission = Permissions.Helpdesk.Request },
            Module = HelpdeskFeature.Key,
            AnyOfPermissions = [Permissions.Helpdesk.Request, Permissions.Helpdesk.ReadAll],
            HelpTopics = ["helpdesk.requests"],
        },
        new("platform.helpdesk", Access.Platform, "/plataforma/soporte")
        {
            Permissions = [PlatformPermissions.Helpdesk.Read],
            HelpTopics = ["helpdesk.inbox"],
        },
        new("platform.helpdesk.detail", Access.Platform, "/plataforma/soporte/{id}")
        {
            Record = new("platformHelpdeskRequest", PlatformHelpdeskReadSource.Requests, 1, "requestId") { RequiredPermission = PlatformPermissions.Helpdesk.Read },
            Permissions = [PlatformPermissions.Helpdesk.Read],
            HelpTopics = ["helpdesk.inbox"],
        },
        new("platform.helpdesk.settings", Access.Platform, "/plataforma/configuracion/soporte")
        {
            Permissions = [PlatformPermissions.Settings.Manage],
            HelpTopics = ["helpdesk.settings"],
        },
    ];
}

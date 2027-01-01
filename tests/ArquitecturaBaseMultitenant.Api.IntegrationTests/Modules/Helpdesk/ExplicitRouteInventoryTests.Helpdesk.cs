namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Contracts;

/// <summary>Rutas instaladas por Soporte, incluida la señal técnica que no está bajo api.</summary>
public sealed partial class ExplicitRouteInventoryTests
{
    static partial void AddHelpdeskRoutes(List<string> routes) => routes.AddRange(
    [
        "GET /api/organization/helpdesk/incidents/{id:guid}",
        "GET /api/organization/helpdesk/limits",
        "GET /api/organization/helpdesk/notice-preferences",
        "PUT /api/organization/helpdesk/notice-preferences",
        "GET /api/organization/helpdesk/own-requests",
        "GET /api/organization/helpdesk/requests",
        "POST /api/organization/helpdesk/requests",
        "GET /api/organization/helpdesk/requests/{id:guid}",
        "DELETE /api/organization/helpdesk/requests/{id:guid}",
        "GET /api/organization/helpdesk/requests/{id:guid}/messages",
        "POST /api/organization/helpdesk/requests/similar/search",
        "POST /api/organization/helpdesk/requests/{id:guid}/joins",
        "POST /api/organization/helpdesk/requests/{id:guid}/replies",
        "POST /api/organization/helpdesk/requests/{id:guid}/confirmation",
        "POST /api/organization/helpdesk/requests/{id:guid}/refresh",
        "PUT /api/organization/helpdesk/requests/{id:guid}/seen",
        "PUT /api/organization/helpdesk/requests/{id:guid}/mute",
        "GET /api/organization/helpdesk/requests/{id:guid}/captures/{fileid:guid}",
        "POST /api/organization/helpdesk/requests/{id:guid}/captures/{fileid:guid}/playback",
        "POST /api/organization/helpdesk/videos",
        "PUT /api/organization/helpdesk/videos/{grantid:guid}/blocks/{n:int}",
        "POST /api/organization/helpdesk/videos/{grantid:guid}/complete",
        "GET /api/platform/helpdesk/incidents",
        "GET /api/platform/helpdesk/incidents/{id:guid}",
        "GET /api/platform/helpdesk/requests",
        "GET /api/platform/helpdesk/requests/{id:guid}",
        "GET /api/platform/helpdesk/requests/{id:guid}/captures/{fileid:guid}",
        "POST /api/platform/helpdesk/requests/{id:guid}/captures/{fileid:guid}/playback",
        "GET /api/platform/helpdesk/requests/{id:guid}/intervention",
        "PUT /api/platform/helpdesk/requests/{id:guid}/intervention",
        "GET /api/platform/helpdesk/settings",
        "PUT /api/platform/helpdesk/settings",
        "POST /webhooks/helpdesk/jira",
    ]);
}

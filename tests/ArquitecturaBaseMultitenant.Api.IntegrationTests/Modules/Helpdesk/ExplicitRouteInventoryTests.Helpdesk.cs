namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Contracts;

/// <summary>Rutas instaladas por Soporte, incluida la señal técnica que no está bajo api.</summary>
public sealed partial class ExplicitRouteInventoryTests
{
    static partial void AddHelpdeskRoutes(List<string> routes) => routes.AddRange(
    [
        "GET /api/organization/helpdesk/limits",
        "GET /api/organization/helpdesk/own-requests",
        "GET /api/organization/helpdesk/requests",
        "POST /api/organization/helpdesk/requests",
        "GET /api/organization/helpdesk/requests/{id:guid}",
        "GET /api/organization/helpdesk/requests/{id:guid}/captures/{fileid:guid}",
        "GET /api/platform/helpdesk/requests",
        "GET /api/platform/helpdesk/requests/{id:guid}",
        "GET /api/platform/helpdesk/requests/{id:guid}/captures/{fileid:guid}",
        "GET /api/platform/helpdesk/settings",
        "PUT /api/platform/helpdesk/settings",
        "POST /webhooks/helpdesk/jira",
    ]);
}

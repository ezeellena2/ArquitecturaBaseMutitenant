using ArquitecturaBaseMultitenant.Api.Authorization;
using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.Features;
using ArquitecturaBaseMultitenant.Api.Modules.Helpdesk.Contracts;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Api.Tenancy;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.AspNetCore.Mvc;

namespace ArquitecturaBaseMultitenant.Api.Modules.Helpdesk.Controllers;

/// <summary>Separa la bandeja de incidentes de la consulta del diagnóstico técnico.</summary>
[ApiController]
[Route("api/platform/helpdesk/incidents")]
[Tags("Soporte")]
[Access(Access.Platform)]
[InstalledModuleRoute(HelpdeskApiModule.ManagementRoute, InstalledModuleRouteCategory.PlatformManagement)]
[HasPlatformPermission(PlatformPermissions.Helpdesk.Read)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class PlatformHelpdeskIncidentsController(IHelpdeskIncidentQueryService service) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<PlatformHelpdeskIncidentsResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> List([FromQuery] PlatformHelpdeskIncidentsHttpQuery query, CancellationToken ct) =>
        (await service.ListAsync(new PlatformHelpdeskIncidentsQuery
        {
            After = query.After,
            Limit = query.Limit ?? CursorRequest.DefaultLimit,
        }, ct)).ToActionResult(this);

    [HttpGet("{id:guid}")]
    [ProducesResponseType<PlatformHelpdeskIncidentDetailResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> Get([FromRoute] Guid id, CancellationToken ct) =>
        (await service.DiagnosisAsync(id, ct)).ToActionResult(this);
}

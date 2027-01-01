using ArquitecturaBaseMultitenant.Api.Authorization;
using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.Features;
using ArquitecturaBaseMultitenant.Api.Modules.Helpdesk.Contracts;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Api.Tenancy;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.AspNetCore.Mvc;

namespace ArquitecturaBaseMultitenant.Api.Modules.Helpdesk.Controllers;

/// <summary>Selección o reanudación por el operador que gestiona las entregas a Jira.</summary>
[ApiController]
[Route("api/platform/helpdesk/requests/{id:guid}/intervention")]
[Tags("Soporte")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Access(Access.Platform)]
[InstalledModuleRoute(HelpdeskApiModule.ManagementRoute, InstalledModuleRouteCategory.PlatformManagement)]
[HasPlatformPermission(PlatformPermissions.Helpdesk.Manage)]
public sealed class PlatformHelpdeskInterventionController(IHelpdeskInterventionService service) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<HelpdeskInterventionResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(500)]
    [ProducesProblem(503)]
    public async Task<IActionResult> Get([FromRoute] Guid id, CancellationToken ct) =>
        (await service.GetAsync(id, ct)).ToActionResult(this);

    [HttpPut]
    [ProducesResponseType(204)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(500)]
    [ProducesProblem(503)]
    public async Task<IActionResult> Apply([FromRoute] Guid id, [FromBody] HelpdeskInterventionHttpRequest request,
        CancellationToken ct) =>
        (await service.ApplyAsync(id, new(request.Action, request.Version, request.Key, request.Reason), ct)).ToActionResult(this);
}

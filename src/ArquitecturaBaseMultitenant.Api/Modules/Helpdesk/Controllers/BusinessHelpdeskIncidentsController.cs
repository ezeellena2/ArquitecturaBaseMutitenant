using ArquitecturaBaseMultitenant.Api.Authorization;
using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Api.Tenancy;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.AspNetCore.Mvc;
using Microsoft.FeatureManagement.Mvc;

namespace ArquitecturaBaseMultitenant.Api.Modules.Helpdesk.Controllers;

/// <summary>Permite abrir la ficha de Sistema desde «De todos» sin revelar información técnica.</summary>
[ApiController]
[Route("api/organization/helpdesk/incidents")]
[Tags("Soporte")]
[Access(Access.Business)]
[FeatureGate(HelpdeskFeature.Key)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class BusinessHelpdeskIncidentsController(IHelpdeskIncidentQueryService service) : ControllerBase
{
    [HttpGet("{id:guid}")]
    [HasPermission(Permissions.Helpdesk.ReadAll)]
    [ProducesResponseType<HelpdeskFailureSummary>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> Get([FromRoute] Guid id, CancellationToken ct) =>
        (await service.SummaryAsync(id, ct)).ToActionResult(this);
}

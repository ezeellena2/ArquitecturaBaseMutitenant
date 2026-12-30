using ArquitecturaBaseMultitenant.Api.Authorization;
using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.Modules.Helpdesk.Contracts;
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

/// <summary>Mensajes del pedido. Consultar una página no marca como vistas las novedades.</summary>
[ApiController]
[Route("api/organization/helpdesk")]
[Tags("Soporte")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Access(Access.Business)]
[FeatureGate(HelpdeskFeature.Key)]
public sealed class HelpdeskConversationController(IHelpdeskMessageQueryService messages, IHelpdeskSeenService seen) : ControllerBase
{
    [HttpGet("requests/{id:guid}/messages")]
    [HasAnyPermission(Permissions.Helpdesk.Request, Permissions.Helpdesk.ReadAll)]
    [ProducesResponseType<HelpdeskMessagePageResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(500)]
    public async Task<IActionResult> GetMessages([FromRoute] Guid id, [FromQuery] string? after, [FromQuery] int? pageSize, CancellationToken ct) =>
        (await messages.ListAsync(id, after, pageSize ?? 20, ct)).ToActionResult(this);

    [HttpPut("requests/{id:guid}/seen")]
    [HasPermission(Permissions.Helpdesk.Request)]
    [ProducesResponseType(204)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(500)]
    public async Task<IActionResult> MarkSeen([FromRoute] Guid id, [FromBody] HelpdeskSeenHttpRequest body, CancellationToken ct) =>
        (await seen.MarkAsync(id, body.SeenRevision, body.Receipt, ct)).ToActionResult(this);
}

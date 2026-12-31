using ArquitecturaBaseMultitenant.Api.Authorization;
using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.Idempotency;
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

/// <summary>Busca pedidos compartidos y permite sumarse al que se leyó sin duplicar el pedido.</summary>
[ApiController]
[Route("api/organization/helpdesk")]
[Tags("Soporte")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Access(Access.Business)]
[FeatureGate(HelpdeskFeature.Key)]
public sealed class HelpdeskParticipationController(IHelpdeskSimilarService similar, IHelpdeskJoinService joins) : ControllerBase
{
    [HttpPost("requests/similar/search")]
    [HasPermission(Permissions.Helpdesk.Request)]
    [ProducesResponseType<HelpdeskSimilarResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> Search([FromBody] HelpdeskSimilarHttpRequest body, CancellationToken ct) =>
        (await similar.SearchAsync(new HelpdeskSimilarRequest(body.Title), ct)).ToActionResult(this);

    [HttpPost("requests/{id:guid}/joins")]
    [HasPermission(Permissions.Helpdesk.Request)]
    [IdempotencyDurable]
    [Idempotent(Mode = IdempotencyMode.DurableReference)]
    [ProducesResponseType<HelpdeskMessageResponse>(202)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(422)]
    [ProducesProblem(500)]
    public async Task<IActionResult> Join([FromRoute] Guid id, [FromBody] HelpdeskJoinHttpRequest body, CancellationToken ct) =>
        (await joins.JoinAsync(id, new HelpdeskJoinRequest(body.Text, body.Version), ct)).ToAcceptedResult(this);
}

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
using ArquitecturaBaseMultitenant.Domain.Results;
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
public sealed class HelpdeskConversationController(IHelpdeskMessageQueryService messages, IHelpdeskSeenService seen,
    IHelpdeskDeletionService deletion, IHelpdeskConversationService conversation) : ControllerBase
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

    [HttpPost("requests/{id:guid}/replies")]
    [HasAnyPermission(Permissions.Helpdesk.Request, Permissions.Helpdesk.ReadAll)]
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
    public async Task<IActionResult> Reply([FromRoute] Guid id, [FromBody] HelpdeskReplyHttpRequest body, CancellationToken ct) =>
        (await conversation.ReplyAsync(id, new HelpdeskReplyRequest(body.Text), ct)).ToAcceptedResult(this);

    [HttpPost("requests/{id:guid}/confirmation")]
    [HasPermission(Permissions.Helpdesk.Request)]
    [IdempotencyDurable]
    [Idempotent(Mode = IdempotencyMode.DurableReference)]
    [ProducesResponseType(202)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(422)]
    [ProducesProblem(500)]
    public async Task<IActionResult> Confirm([FromRoute] Guid id, [FromBody] HelpdeskConfirmationHttpRequest body, CancellationToken ct)
    {
        var saved = await conversation.ConfirmAsync(id, new HelpdeskConfirmationRequest(body.Fixed, body.Resolution, body.Text), ct);
        // El 202 sigue sin cuerpo: el identificador del mensaje es para el comprobante de los canales.
        return (saved.IsFailure ? Result.Failure(saved.Error) : Result.Success()).ToAcceptedResult(this);
    }

    [HttpPost("requests/{id:guid}/refresh")]
    [HasAnyPermission(Permissions.Helpdesk.Request, Permissions.Helpdesk.ReadAll)]
    [Idempotent]
    [ProducesResponseType(202)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(422)]
    [ProducesProblem(500)]
    public async Task<IActionResult> Refresh([FromRoute] Guid id, CancellationToken ct) =>
        (await conversation.RefreshAsync(id, ct)).ToAcceptedResult(this);

    [HttpDelete("requests/{id:guid}")]
    [HasAnyPermission(Permissions.Helpdesk.Request, Permissions.Helpdesk.ReadAll)]
    [ProducesResponseType(204)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(500)]
    public async Task<IActionResult> Delete([FromRoute] Guid id, [FromQuery] uint version, CancellationToken ct) =>
        (await deletion.DeleteAsync(id, version, ct)).ToActionResult(this);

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

using ArquitecturaBaseMultitenant.Api.Authorization;
using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.Idempotency;
using ArquitecturaBaseMultitenant.Api.Modules.Helpdesk.Contracts;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Api.Tenancy;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.AspNetCore.Mvc;
using Microsoft.FeatureManagement.Mvc;

namespace ArquitecturaBaseMultitenant.Api.Modules.Helpdesk.Controllers;

/// <summary>Subida privada por partes para quien inicia el pedido. La reserva es el único identificador público.</summary>
[ApiController]
[Route("api/organization/helpdesk/videos")]
[Tags("Soporte")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Access(Access.Business)]
[FeatureGate(HelpdeskFeature.Key)]
[HasPermission(Permissions.Helpdesk.Request)]
public sealed class HelpdeskVideoController(IHelpdeskVideoReservationService reservations, IHelpdeskVideoUploadService uploads)
    : ControllerBase
{
    [HttpPost]
    [IdempotencyDurable]
    [Idempotent(Mode = IdempotencyMode.DurableReference)]
    [ProducesResponseType<HelpdeskVideoGrantResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(422)]
    [ProducesProblem(429)]
    [ProducesProblem(500)]
    public async Task<IActionResult> Reserve([FromBody] HelpdeskVideoHttpRequest request, CancellationToken ct) =>
        (await reservations.ReserveAsync(request.ByteLength, request.MediaType, request.PreviousGrantId, ct)).ToReferencedResult(this);

    [HttpPut("{grantId:guid}/blocks/{n:int}")]
    [Consumes("application/octet-stream")]
    [RequestSizeLimit(FileUploadGrant.BlockSize)]
    [ProducesResponseType(204)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(413)]
    [ProducesProblem(429)]
    [ProducesProblem(500)]
    public Task<IActionResult> Upload([FromRoute] Guid grantId, [FromRoute] int n, CancellationToken ct) =>
        this.UploadBlockAsync(uploads, grantId, n, ct);

    // El cierre consume la reserva una sola vez. Cada reintento relee su recibo con los permisos vigentes.
    [HttpPost("{grantId:guid}/complete")]
    [ProducesResponseType<HelpdeskVideoGrantResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(500)]
    public async Task<IActionResult> Complete([FromRoute] Guid grantId, CancellationToken ct) =>
        (await uploads.CompleteAsync(grantId, ct)).ToActionResult(this);
}

using ArquitecturaBaseMultitenant.Api.Authorization;
using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.Idempotency;
using ArquitecturaBaseMultitenant.Api.Modules.Forms.Contracts;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Api.Tenancy;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Models.Common;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.AspNetCore.Mvc;
using Microsoft.FeatureManagement.Mvc;

namespace ArquitecturaBaseMultitenant.Api.Modules.Forms.Controllers;

/// <summary>Contrato de corrección y anulación de respuestas.</summary>
[ApiController]
[Route("api/organization/forms")]
[Tags("Forms")]
[Access(Access.Business)]
[FeatureGate("forms")]
[HasPermission(Permissions.Forms.RecordsCorrect)]
public sealed class BusinessFormCorrectionsController(IFormRecordVoidService voids, IFormRecordCorrectionService corrections) : ControllerBase
{
    [HttpGet("{id:guid}/records/{recordId:guid}/correction")]
    [ProducesResponseType<FormRecordCorrectionResponse>(200)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(500)]
    public async Task<IActionResult> GetCorrection([FromRoute] Guid id, [FromRoute] Guid recordId, CancellationToken ct) =>
        (await corrections.GetAsync(id, recordId, own: false, ct)).ToActionResult(this);

    [HttpGet("{id:guid}/records/{recordId:guid}/correction/questions/{fieldId:guid}/options")]
    [ProducesResponseType<PagedResult<FormEntryOptionResponse>>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(500)]
    public async Task<IActionResult> ListCorrectionOptions([FromRoute] Guid id, [FromRoute] Guid recordId, [FromRoute] Guid fieldId,
        [FromQuery] FormEntryOptionsHttpQuery query, CancellationToken ct) =>
        (await corrections.ListOptionsAsync(id, recordId, fieldId, query.ToRequest(), own: false, ct)).ToActionResult(this);

    [HttpPost("{id:guid}/records/{recordId:guid}/corrections")]
    [FormsEntryUploadSlot]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(FormsEntryUploadSlotAttribute.MaxMultipartBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = FormsEntryUploadSlotAttribute.MaxMultipartBytes)]
    [IdempotencyDurable(RememberMalformedMultipart = true)]
    [Idempotent(Mode = IdempotencyMode.DurableReference)]
    [ResponseVersion("Version")]
    [ProducesResponseType<FormRecordCorrectedResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(413)]
    [ProducesProblem(422)]
    [ProducesProblem(429)]
    [ProducesProblem(500)]
    public async Task<IActionResult> Correct([FromRoute] Guid id,
        [FromRoute] Guid recordId,
        [FromForm] FormRecordCorrectionHttpRequest request, CancellationToken ct) =>
        (await corrections.CorrectAsync(id, recordId, request.ToRequest(Request.Form.Files), own: false, ct)).ToReferencedResult(this);

    [HttpPost("{id:guid}/records/{recordId:guid}/void")]
    [Idempotent]
    [ResponseVersion("Version")]
    [ProducesResponseType<VersionResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(500)]
    public async Task<IActionResult> Void([FromRoute] Guid id,
        [FromRoute] Guid recordId,
        [FromBody] FormRecordVoidHttpRequest request, CancellationToken ct) =>
        (await voids.VoidAsync(id, recordId, new FormRecordVoidRequest(request.Reason, request.Version), own: false, ct))
            .ToActionResult(this);
}

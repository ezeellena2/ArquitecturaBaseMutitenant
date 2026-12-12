using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.Files;
using ArquitecturaBaseMultitenant.Api.Idempotency;
using ArquitecturaBaseMultitenant.Api.Modules.Forms.Contracts;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Models.Common;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.AspNetCore.Mvc;

namespace ArquitecturaBaseMultitenant.Api.Modules.Forms.Controllers;

public sealed partial class BusinessFormEntryController
{
    [HttpGet("{id:guid}/own-records/{recordId:guid}/pdf")]
    [ProducesResponseType<byte[]>(200, "application/pdf")]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> GetOwnPdf([FromRoute] Guid id,
        [FromRoute] Guid recordId,
        [FromQuery] Guid? documentId, CancellationToken ct) =>
        (await pdf.OpenAsync(id, recordId, documentId, own: true, ct)).ToFileResult(this);

    [HttpGet("{id:guid}/own-records/{recordId:guid}/history")]
    [ProducesResponseType<PagedResult<FormRecordHistoryResponse>>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    [ProducesProblem(501)]
    public IActionResult GetOwnHistory([FromRoute] Guid id,
        [FromRoute] Guid recordId,
        [FromQuery] FormWorkflowPageHttpQuery query) =>
        Result.Failure(ContractErrors.NotImplemented).ToActionResult(this);

    [HttpGet("{id:guid}/own-records/{recordId:guid}/correction")]
    [ProducesResponseType<FormRecordCorrectionResponse>(200)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(500)]
    public async Task<IActionResult> GetOwnCorrection([FromRoute] Guid id, [FromRoute] Guid recordId, CancellationToken ct) =>
        (await corrections.GetAsync(id, recordId, own: true, ct)).ToActionResult(this);

    [HttpGet("{id:guid}/own-records/{recordId:guid}/correction/questions/{fieldId:guid}/options")]
    [ProducesResponseType<PagedResult<FormEntryOptionResponse>>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(500)]
    public async Task<IActionResult> ListOwnCorrectionOptions([FromRoute] Guid id, [FromRoute] Guid recordId, [FromRoute] Guid fieldId,
        [FromQuery] FormEntryOptionsHttpQuery query, CancellationToken ct) =>
        (await corrections.ListOptionsAsync(id, recordId, fieldId, query.ToRequest(), own: true, ct)).ToActionResult(this);

    [HttpPost("{id:guid}/own-records/{recordId:guid}/corrections")]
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
    public async Task<IActionResult> CorrectOwn([FromRoute] Guid id,
        [FromRoute] Guid recordId,
        [FromForm] FormRecordCorrectionHttpRequest request, CancellationToken ct) =>
        (await corrections.CorrectAsync(id, recordId, request.ToRequest(Request.Form.Files), own: true, ct)).ToReferencedResult(this);

    [HttpPost("{id:guid}/own-records/{recordId:guid}/void")]
    [Idempotent]
    [ResponseVersion("Version")]
    [ProducesResponseType<VersionResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(500)]
    public async Task<IActionResult> VoidOwn([FromRoute] Guid id,
        [FromRoute] Guid recordId,
        [FromBody] FormRecordVoidHttpRequest request, CancellationToken ct) =>
        (await voids.VoidAsync(id, recordId, new FormRecordVoidRequest(request.Reason, request.Version), own: true, ct))
            .ToActionResult(this);
}

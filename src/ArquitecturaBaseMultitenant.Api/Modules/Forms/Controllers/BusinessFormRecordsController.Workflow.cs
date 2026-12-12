using ArquitecturaBaseMultitenant.Api.Authorization;
using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.Files;
using ArquitecturaBaseMultitenant.Api.Modules.Forms.Contracts;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ArquitecturaBaseMultitenant.Api.Modules.Forms.Controllers;

public sealed partial class BusinessFormRecordsController
{
    [HttpGet("{id:guid}/records/{recordId:guid}/workflow")]
    [HasPermission(Permissions.Forms.RecordsRead)]
    [ProducesResponseType<FormRecordWorkflowResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> GetWorkflow([FromRoute] Guid id, [FromRoute] Guid recordId,
        [FromQuery] string? deliveryAfter, [FromQuery] int? deliveryLimit, CancellationToken ct) =>
        (await workflow.GetAsync(id, recordId, new FormWorkflowDeliveryHistoryRequest
        {
            After = deliveryAfter,
            Limit = deliveryLimit ?? CursorRequest.DefaultLimit,
        }, ct)).ToActionResult(this);

    [HttpGet("{id:guid}/records/{recordId:guid}/pdf")]
    [HasPermission(Permissions.Forms.RecordsRead)]
    [ProducesResponseType<byte[]>(200, "application/pdf")]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> GetPdf([FromRoute] Guid id,
        [FromRoute] Guid recordId,
        [FromQuery] Guid? documentId, CancellationToken ct) =>
        (await pdf.OpenAsync(id, recordId, documentId, own: false, ct)).ToFileResult(this);

    [HttpGet("{id:guid}/records/{recordId:guid}/history")]
    [HasPermission(Permissions.Forms.RecordsRead)]
    [ProducesResponseType<PagedResult<FormRecordHistoryResponse>>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> GetHistory([FromRoute] Guid id,
        [FromRoute] Guid recordId,
        [FromQuery] FormWorkflowPageHttpQuery query, CancellationToken ct) =>
        (await history.ListAsync(id, recordId, query.ToHistoryRequest(), own: false, ct)).ToActionResult(this);
}

using ArquitecturaBaseMultitenant.Api.Authorization;
using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.Idempotency;
using ArquitecturaBaseMultitenant.Api.Modules.Forms.Contracts;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Api.Tenancy;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.AspNetCore.Mvc;
using Microsoft.FeatureManagement.Mvc;

namespace ArquitecturaBaseMultitenant.Api.Modules.Forms.Controllers;

/// <summary>Contrato de respuestas por aprobar y sus decisiones.</summary>
[ApiController]
[Route("api/organization/forms")]
[Tags("Forms")]
[Access(Access.Business)]
[FeatureGate("forms")]
[HasPermission(Permissions.Forms.ApprovalsDecide)]
public sealed class BusinessFormApprovalsController(IFormApprovalService approvals, IFormApprovalQueueService queue) : ControllerBase
{
    [HttpGet("pending")]
    [ProducesResponseType<PagedResult<PendingFormApprovalsResponse>>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> ListPending([FromQuery] FormWorkflowSearchHttpQuery query, CancellationToken ct) =>
        (await queue.ListPendingAsync(new FormApprovalPageRequest
        {
            Page = query.Page ?? PagedRequest.DefaultPage,
            PageSize = query.PageSize ?? PagedRequest.DefaultPageSize,
            Search = query.Search,
            FolderId = query.FolderId,
            WithoutFolder = query.WithoutFolder ?? false,
        }, ct)).ToActionResult(this);

    [HttpGet("{id:guid}/approvals")]
    [ProducesResponseType<PagedResult<FormApprovalItemResponse>>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> ListApprovals([FromRoute] Guid id, [FromQuery] FormWorkflowPageHttpQuery query, CancellationToken ct) =>
        (await queue.ListAsync(id, new FormApprovalPageRequest
        {
            Page = query.Page ?? PagedRequest.DefaultPage,
            PageSize = query.PageSize ?? PagedRequest.DefaultPageSize,
        }, ct)).ToActionResult(this);

    [HttpGet("{id:guid}/approvals/{taskId:guid}")]
    [ProducesResponseType<FormApprovalDetailResponse>(200)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> GetApproval([FromRoute] Guid id, [FromRoute] Guid taskId, CancellationToken ct) =>
        (await queue.GetAsync(id, taskId, ct)).ToActionResult(this);

    [HttpGet("{id:guid}/approvals/{taskId:guid}/continuation")]
    [ProducesResponseType<FormApprovalContinuationResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> GetApprovalContinuation([FromRoute] Guid id,
        [FromRoute] Guid taskId,
        [FromQuery] FormApprovalContinuationHttpQuery query,
        CancellationToken ct) =>
        (await queue.ContinueAsync(id, taskId, new(query.Direction ?? "next", query.Limit ?? FormApprovalContinuationRequest.MaxLimit), ct))
        .ToActionResult(this);

    [HttpPost("{id:guid}/records/{recordId:guid}/decision")]
    [Idempotent]
    [ResponseVersion("Version")]
    [ProducesResponseType<FormApprovalDecisionResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(500)]
    public async Task<IActionResult> Decide([FromRoute] Guid id,
        [FromRoute] Guid recordId,
        [FromBody] FormApprovalDecisionHttpRequest request,
        CancellationToken ct) =>
        (await approvals.DecideAsync(id, recordId, new(request.Decision, request.Reason, request.Version), ct)).ToActionResult(this);
}

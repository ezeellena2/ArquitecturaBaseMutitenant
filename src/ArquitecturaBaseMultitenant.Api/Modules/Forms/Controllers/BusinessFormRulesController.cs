using ArquitecturaBaseMultitenant.Api.Authorization;
using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.Files;
using ArquitecturaBaseMultitenant.Api.Idempotency;
using ArquitecturaBaseMultitenant.Api.Modules.Forms.Contracts;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Api.RateLimiting;
using ArquitecturaBaseMultitenant.Api.Tenancy;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Models.Common;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Settings;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.AspNetCore.Mvc;
using Microsoft.FeatureManagement.Mvc;

namespace ArquitecturaBaseMultitenant.Api.Modules.Forms.Controllers;

/// <summary>Contrato de reglas, diseño PDF y reintentos.</summary>
[ApiController]
[Route("api/organization/forms")]
[Tags("Forms")]
[Access(Access.Business)]
[FeatureGate("forms")]
[HasPermission(Permissions.Forms.RulesManage)]
public sealed class BusinessFormRulesController(IFormRuleService rules, IFormPdfDesignService pdf, IFormActionRetryService retry,
    IFormRuleProposalService proposals) : ControllerBase
{
    [HttpGet("{id:guid}/rules")]
    [ProducesResponseType<FormRulesResponse>(200)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> GetRules([FromRoute] Guid id, CancellationToken ct) =>
        (await rules.GetAsync(id, ct)).ToActionResult(this);

    [HttpPut("{id:guid}/rules")]
    [ProducesResponseType<FormRuleRevisionUpdatedResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(500)]
    public async Task<IActionResult> UpdateRules([FromRoute] Guid id, [FromBody] FormRulesUpdateHttpRequest request, CancellationToken ct) =>
        (await rules.UpdateAsync(id, request.Revision, request.Rules, ct)).ToActionResult(this);

    [HttpPost("{id:guid}/rules/proposals")]
    [FeatureGate("assistant")]
    [RateLimit(RateLimitProfile.AssistantConversation)]
    [ProducesResponseType<FormRuleProposalResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(429)]
    [ProducesProblem(500)]
    [ProducesProblem(503)]
    public async Task<IActionResult> ProposeRule([FromRoute] Guid id, [FromBody] FormRuleProposalHttpRequest request, CancellationToken ct) =>
        (await proposals.ProposeAsync(id, request.Text, ct)).ToActionResult(this);

    [HttpGet("{id:guid}/rules/revisions")]
    [ProducesResponseType<PagedResult<FormRuleRevisionResponse>>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> ListRuleRevisions([FromRoute] Guid id, [FromQuery] FormWorkflowPageHttpQuery query, CancellationToken ct) =>
        (await rules.ListRevisionsAsync(id, Page(query.Page, query.PageSize), ct)).ToActionResult(this);

    [HttpGet("{id:guid}/rules/revisions/{revision:int}")]
    [ProducesResponseType<FormRulesResponse>(200)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> GetRuleRevision([FromRoute] Guid id, [FromRoute] int revision, CancellationToken ct) =>
        (await rules.GetRevisionAsync(id, revision, ct)).ToActionResult(this);

    [HttpGet("{id:guid}/rules/options/roles")]
    [ProducesResponseType<PagedResult<FormRuleRoleOptionResponse>>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> ListRuleRoles([FromRoute] Guid id, [FromQuery] FormWorkflowSearchHttpQuery query, CancellationToken ct) =>
        (await rules.ListRolesAsync(id, Page(query.Page, query.PageSize, query.Search), ct)).ToActionResult(this);

    [HttpGet("{id:guid}/rules/options/members")]
    [ProducesResponseType<PagedResult<FormRuleMemberOptionResponse>>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> ListRuleMembers([FromRoute] Guid id, [FromQuery] FormWorkflowSearchHttpQuery query, CancellationToken ct) =>
        (await rules.ListMembersAsync(id, Page(query.Page, query.PageSize, query.Search), ct)).ToActionResult(this);

    [HttpGet("{id:guid}/rules/options/templates")]
    [ProducesResponseType<PagedResult<FormRuleTemplateOptionResponse>>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> ListRuleTemplates([FromRoute] Guid id, [FromQuery] FormWorkflowSearchHttpQuery query, CancellationToken ct) =>
        (await rules.ListTemplatesAsync(id, Page(query.Page, query.PageSize, query.Search), ct)).ToActionResult(this);

    [HttpGet("{id:guid}/rules/questions/{fieldId:guid}/options")]
    [ProducesResponseType<PagedResult<FormRuleQuestionOptionResponse>>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> ListRuleQuestionOptions([FromRoute] Guid id, [FromRoute] Guid fieldId,
        [FromQuery] FormWorkflowSearchHttpQuery query, CancellationToken ct) =>
        (await rules.ListQuestionOptionsAsync(id, fieldId, Page(query.Page, query.PageSize, query.Search), ct)).ToActionResult(this);

    private static FormRulePageRequest Page(int? page, int? pageSize, string? search = null) => new()
    {
        Page = page ?? PagedRequest.DefaultPage,
        PageSize = pageSize ?? PagedRequest.DefaultPageSize,
        Search = search,
    };

    [HttpGet("{id:guid}/pdf-design")]
    [ProducesResponseType<FormPdfDesignResponse>(200)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> GetPdfDesign([FromRoute] Guid id, CancellationToken ct) =>
        (await pdf.GetAsync(id, ct)).ToActionResult(this);

    [HttpPut("{id:guid}/pdf-design")]
    [ProducesResponseType<FormRuleRevisionUpdatedResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(500)]
    public async Task<IActionResult> UpdatePdfDesign([FromRoute] Guid id, [FromBody] FormPdfDesignUpdateHttpRequest request,
        CancellationToken ct) =>
        (await pdf.UpdateAsync(id, request.Revision, request.Design, ct)).ToActionResult(this);

    [HttpPost("{id:guid}/pdf-design/preview")]
    [ProducesResponseType<byte[]>(200, "application/pdf")]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> PreviewPdf([FromRoute] Guid id, [FromBody] FormPdfDesignPreviewHttpRequest request,
        CancellationToken ct) => (await pdf.PreviewAsync(id, request.Design, ct)).ToFileResult(this);

    [HttpPost("{id:guid}/records/{recordId:guid}/executions/{executionId:guid}/retry")]
    [Idempotent]
    [ResponseVersion("Version")]
    [ProducesResponseType<VersionResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(500)]
    public async Task<IActionResult> RetryExecution([FromRoute] Guid id,
        [FromRoute] Guid recordId,
        [FromRoute] Guid executionId,
        [FromBody] FormActionRetryHttpRequest request, CancellationToken ct) =>
        (await retry.RetryAsync(id, recordId, executionId, request.Version, ct)).ToActionResult(this);

    [HttpPost("{id:guid}/records/{recordId:guid}/executions/{executionId:guid}/recipients/{recipientId:guid}/retry")]
    [Idempotent]
    [ResponseVersion("Version")]
    [ProducesResponseType<VersionResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(500)]
    public async Task<IActionResult> RetryRecipient([FromRoute] Guid id,
        [FromRoute] Guid recordId,
        [FromRoute] Guid executionId,
        [FromRoute] Guid recipientId,
        [FromBody] FormActionRetryHttpRequest request, CancellationToken ct) =>
        (await retry.RetryRecipientAsync(id, recordId, executionId, recipientId, request.Version, ct)).ToActionResult(this);
}

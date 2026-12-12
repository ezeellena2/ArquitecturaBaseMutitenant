using ArquitecturaBaseMultitenant.Api.Authorization;
using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.Idempotency;
using ArquitecturaBaseMultitenant.Api.Modules.Forms.Contracts;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Api.Tenancy;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Models.Common;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Results;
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
public sealed class BusinessFormRulesController : ControllerBase
{
    [HttpGet("{id:guid}/rules")]
    [ProducesResponseType<FormRulesResponse>(200)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    [ProducesProblem(501)]
    public IActionResult GetRules([FromRoute] Guid id) =>
        Result.Failure(ContractErrors.NotImplemented).ToActionResult(this);

    [HttpPut("{id:guid}/rules")]
    [ProducesResponseType<FormRuleRevisionUpdatedResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(500)]
    [ProducesProblem(501)]
    public IActionResult UpdateRules([FromRoute] Guid id, [FromBody] FormRulesUpdateHttpRequest request) =>
        Result.Failure(ContractErrors.NotImplemented).ToActionResult(this);

    [HttpGet("{id:guid}/rules/revisions")]
    [ProducesResponseType<PagedResult<FormRuleRevisionResponse>>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    [ProducesProblem(501)]
    public IActionResult ListRuleRevisions([FromRoute] Guid id, [FromQuery] FormWorkflowPageHttpQuery query) =>
        Result.Failure(ContractErrors.NotImplemented).ToActionResult(this);

    [HttpGet("{id:guid}/rules/revisions/{revision:int}")]
    [ProducesResponseType<FormRulesResponse>(200)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    [ProducesProblem(501)]
    public IActionResult GetRuleRevision([FromRoute] Guid id, [FromRoute] int revision) =>
        Result.Failure(ContractErrors.NotImplemented).ToActionResult(this);

    [HttpGet("{id:guid}/rules/options/roles")]
    [ProducesResponseType<PagedResult<FormRuleRoleOptionResponse>>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    [ProducesProblem(501)]
    public IActionResult ListRuleRoles([FromRoute] Guid id, [FromQuery] FormWorkflowSearchHttpQuery query) =>
        Result.Failure(ContractErrors.NotImplemented).ToActionResult(this);

    [HttpGet("{id:guid}/rules/options/members")]
    [ProducesResponseType<PagedResult<FormRuleMemberOptionResponse>>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    [ProducesProblem(501)]
    public IActionResult ListRuleMembers([FromRoute] Guid id, [FromQuery] FormWorkflowSearchHttpQuery query) =>
        Result.Failure(ContractErrors.NotImplemented).ToActionResult(this);

    [HttpGet("{id:guid}/rules/options/templates")]
    [ProducesResponseType<PagedResult<FormRuleTemplateOptionResponse>>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    [ProducesProblem(501)]
    public IActionResult ListRuleTemplates([FromRoute] Guid id, [FromQuery] FormWorkflowSearchHttpQuery query) =>
        Result.Failure(ContractErrors.NotImplemented).ToActionResult(this);

    [HttpGet("{id:guid}/rules/questions/{fieldId:guid}/options")]
    [ProducesResponseType<PagedResult<FormRuleQuestionOptionResponse>>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    [ProducesProblem(501)]
    public IActionResult ListRuleQuestionOptions([FromRoute] Guid id, [FromRoute] Guid fieldId,
        [FromQuery] FormWorkflowSearchHttpQuery query) =>
        Result.Failure(ContractErrors.NotImplemented).ToActionResult(this);

    [HttpGet("{id:guid}/pdf-design")]
    [ProducesResponseType<FormPdfDesignResponse>(200)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    [ProducesProblem(501)]
    public IActionResult GetPdfDesign([FromRoute] Guid id) =>
        Result.Failure(ContractErrors.NotImplemented).ToActionResult(this);

    [HttpPut("{id:guid}/pdf-design")]
    [ProducesResponseType<FormRuleRevisionUpdatedResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(500)]
    [ProducesProblem(501)]
    public IActionResult UpdatePdfDesign([FromRoute] Guid id, [FromBody] FormPdfDesignUpdateHttpRequest request) =>
        Result.Failure(ContractErrors.NotImplemented).ToActionResult(this);

    [HttpPost("{id:guid}/pdf-design/preview")]
    [ProducesResponseType<byte[]>(200, "application/pdf")]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    [ProducesProblem(501)]
    public IActionResult PreviewPdf([FromRoute] Guid id, [FromBody] FormPdfDesignPreviewHttpRequest request) =>
        Result.Failure(ContractErrors.NotImplemented).ToActionResult(this);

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
    [ProducesProblem(501)]
    public IActionResult RetryExecution([FromRoute] Guid id,
        [FromRoute] Guid recordId,
        [FromRoute] Guid executionId,
        [FromBody] FormActionRetryHttpRequest request) =>
        Result.Failure(ContractErrors.NotImplemented).ToActionResult(this);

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
    [ProducesProblem(501)]
    public IActionResult RetryRecipient([FromRoute] Guid id,
        [FromRoute] Guid recordId,
        [FromRoute] Guid executionId,
        [FromRoute] Guid recipientId,
        [FromBody] FormActionRetryHttpRequest request) =>
        Result.Failure(ContractErrors.NotImplemented).ToActionResult(this);
}

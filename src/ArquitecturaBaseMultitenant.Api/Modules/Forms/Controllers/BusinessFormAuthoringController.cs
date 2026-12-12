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

[ApiController]
[Route("api/organization/forms")]
[Tags("Forms")]
[Access(Access.Business)]
[FeatureGate("forms")]
public sealed class BusinessFormAuthoringController : ControllerBase
{
    [HttpPost("assistant-proposals")]
    [HasPermission(Permissions.Forms.Read)]
    [HasPermission(Permissions.Forms.Manage)]
    [Idempotent]
    [ProducesResponseType<FormDetailResponse>(201)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(422)]
    [ProducesProblem(500)]
    [ProducesProblem(501)]
    public IActionResult CreateForm([FromBody] CreateFormFromAssistantHttpRequest request) =>
        Result.Failure(ContractErrors.NotImplemented).ToActionResult(this);

    [HttpPost("catalogs/assistant-proposals")]
    [HasPermission(Permissions.Forms.CatalogsRead)]
    [HasPermission(Permissions.Forms.CatalogsManage)]
    [Idempotent]
    [ProducesResponseType<FormCatalogResponse>(201)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(422)]
    [ProducesProblem(500)]
    [ProducesProblem(501)]
    public IActionResult CreateCatalog([FromBody] CreateFormFromAssistantHttpRequest request) =>
        Result.Failure(ContractErrors.NotImplemented).ToActionResult(this);

    [HttpPost("catalogs/{id:guid}/approval")]
    [HasPermission(Permissions.Forms.CatalogsManage)]
    [ResponseVersion("Version")]
    [ProducesResponseType<VersionResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(500)]
    [ProducesProblem(501)]
    public IActionResult ApproveCatalog([FromRoute] Guid id, [FromBody] ApproveProposedCatalogHttpRequest request) =>
        Result.Failure(ContractErrors.NotImplemented).ToActionResult(this);

    [HttpDelete("catalogs/{id:guid}")]
    [HasPermission(Permissions.Forms.CatalogsManage)]
    [ProducesResponseType(204)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(500)]
    [ProducesProblem(501)]
    public IActionResult DiscardCatalog([FromRoute] Guid id, [FromQuery] uint version) =>
        Result.Failure(ContractErrors.NotImplemented).ToActionResult(this);

    [HttpGet("{id:guid}/reading/stats")]
    [HasPermission(Permissions.Forms.Read)]
    [ProducesResponseType<FormReadingStatsResponse>(200)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    [ProducesProblem(501)]
    public IActionResult ReadingStats([FromRoute] Guid id) => Result.Failure(ContractErrors.NotImplemented).ToActionResult(this);

    [HttpGet("{id:guid}/reading/examples")]
    [HasPermission(Permissions.Forms.Read)]
    [HasPermission(Permissions.Forms.RecordsRead)]
    [ProducesResponseType<PagedResult<FormReadingExampleResponse>>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    [ProducesProblem(501)]
    public IActionResult ReadingExamples([FromRoute] Guid id, [FromQuery] FormReadingExamplesHttpQuery query) =>
        Result.Failure(ContractErrors.NotImplemented).ToActionResult(this);
}

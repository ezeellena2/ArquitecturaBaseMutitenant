using ArquitecturaBaseMultitenant.Api.Authorization;
using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.Idempotency;
using ArquitecturaBaseMultitenant.Api.Modules.Forms.Contracts;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Api.Tenancy;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.FeatureManagement.Mvc;
using Microsoft.AspNetCore.Mvc;

namespace ArquitecturaBaseMultitenant.Api.Modules.Forms.Controllers;

/// <summary>Biblioteca publicada y copia al borrador de la organización.</summary>
[ApiController]
[Route("api/organization/forms")]
[Tags("Forms")]
[Access(Access.Business)]
[FeatureGate("forms")]
[HasPermission(Permissions.Forms.Manage)]
public sealed class BusinessFormTemplatesController : ControllerBase
{
    [HttpGet("templates")]
    [ProducesResponseType<PagedResult<FormLibraryItemResponse>>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    [ProducesProblem(501)]
    public IActionResult List([FromQuery] FormLibraryListHttpQuery query) => Result.Failure(ContractErrors.NotImplemented).ToActionResult(this);

    [HttpGet("template-categories")]
    [ProducesResponseType<PagedResult<FormLibraryCategoryResponse>>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    [ProducesProblem(501)]
    public IActionResult ListCategories([FromQuery] FormLibraryCategoryHttpQuery query) => Result.Failure(ContractErrors.NotImplemented).ToActionResult(this);

    [HttpGet("templates/{id:guid}")]
    [ProducesResponseType<FormLibraryDetailResponse>(200)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    [ProducesProblem(501)]
    public IActionResult Get([FromRoute] Guid id) => Result.Failure(ContractErrors.NotImplemented).ToActionResult(this);

    [HttpGet("templates/{id:guid}/use-proposal")]
    [ProducesResponseType<FormTemplateUseProposalResponse>(200)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    [ProducesProblem(501)]
    public IActionResult GetUseProposal([FromRoute] Guid id) => Result.Failure(ContractErrors.NotImplemented).ToActionResult(this);

    [HttpPost("templates/{id:guid}/use")]
    [Idempotent(Mode = IdempotencyMode.BufferedJson)]
    [ProducesResponseType<FormDetailResponse>(201)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(422)]
    [ProducesProblem(500)]
    [ProducesProblem(501)]
    public IActionResult Use([FromRoute] Guid id, [FromBody] UseFormTemplateHttpRequest request) => Result.Failure(ContractErrors.NotImplemented).ToActionResult(this);
}

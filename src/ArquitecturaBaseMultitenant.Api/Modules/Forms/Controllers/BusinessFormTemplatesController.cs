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

/// <summary>Biblioteca publicada y copia al borrador de la organización.</summary>
[ApiController]
[Route("api/organization/forms")]
[Tags("Forms")]
[Access(Access.Business)]
[FeatureGate("forms")]
[HasPermission(Permissions.Forms.Manage)]
public sealed class BusinessFormTemplatesController(IFormTemplateLibraryService library, IFormTemplateUseService usage) : ControllerBase
{
    [HttpGet("templates")]
    [ProducesResponseType<PagedResult<FormLibraryItemResponse>>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> List([FromQuery] FormLibraryListHttpQuery query, CancellationToken ct) =>
        (await library.ListAsync(new FormLibraryListRequest
        {
            Page = query.Page ?? PagedRequest.DefaultPage,
            PageSize = query.PageSize ?? PagedRequest.DefaultPageSize,
            Search = query.Search,
            CategoryId = query.CategoryId,
        }, ct)).ToActionResult(this);

    [HttpGet("template-categories")]
    [ProducesResponseType<PagedResult<FormLibraryCategoryResponse>>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> ListCategories([FromQuery] FormLibraryCategoryHttpQuery query, CancellationToken ct) =>
        (await library.ListCategoriesAsync(new FormLibraryCategoryRequest
        {
            Page = query.Page ?? PagedRequest.DefaultPage,
            PageSize = query.PageSize ?? PagedRequest.DefaultPageSize,
            Search = query.Search,
        }, ct)).ToActionResult(this);

    [HttpGet("templates/{id:guid}")]
    [ProducesResponseType<FormLibraryDetailResponse>(200)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> Get([FromRoute] Guid id, CancellationToken ct) =>
        (await library.GetAsync(id, ct)).ToActionResult(this);

    [HttpGet("templates/{id:guid}/use-proposal")]
    [ProducesResponseType<FormTemplateUseProposalResponse>(200)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> GetUseProposal([FromRoute] Guid id, CancellationToken ct) =>
        (await usage.GetProposalAsync(id, ct)).ToActionResult(this);

    [HttpPost("templates/{id:guid}/use")]
    [IdempotencyDurable]
    [Idempotent(Mode = IdempotencyMode.DurableReference)]
    [ProducesResponseType<FormDetailResponse>(201)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(422)]
    [ProducesProblem(500)]
    public async Task<IActionResult> Use([FromRoute] Guid id, [FromBody] UseFormTemplateHttpRequest request, CancellationToken ct) =>
        (await usage.UseAsync(new UseFormTemplateRequest(id, request.Name, request.Prefix, request.FolderId), ct))
        .ToReferencedResult(this);
}

using ArquitecturaBaseMultitenant.Api.Authorization;
using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.Features;
using ArquitecturaBaseMultitenant.Api.Idempotency;
using ArquitecturaBaseMultitenant.Api.Modules.Forms.Contracts;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Api.Tenancy;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Models.Common;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.AspNetCore.Mvc;

namespace ArquitecturaBaseMultitenant.Api.Modules.Forms.Controllers;

/// <summary>Administración de plantillas y categorías globales.</summary>
[ApiController]
[Route("api/platform/forms")]
[Tags("Forms Platform management")]
[Access(Access.Platform)]
[InstalledModuleRoute(FormsApiModule.ManagementRoute, InstalledModuleRouteCategory.PlatformManagement)]
[HasPlatformPermission(PlatformPermissions.Forms.ManageTemplates)]
public sealed class PlatformFormTemplatesController(IFormTemplateService templates, IFormTemplateCategoryService categories)
    : ControllerBase
{
    [HttpGet("templates")]
    [ProducesResponseType<PagedResult<FormTemplateListItemResponse>>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> List([FromQuery] FormTemplateListHttpQuery query, CancellationToken ct) =>
        (await templates.ListAsync(new FormTemplateListRequest
        {
            Page = query.Page ?? PagedRequest.DefaultPage,
            PageSize = query.PageSize ?? PagedRequest.DefaultPageSize,
            Search = query.Search,
            Sort = query.Sort,
            State = query.State,
            CategoryId = query.CategoryId,
        }, ct)).ToActionResult(this);

    [HttpGet("templates/filter-counts")]
    [ProducesResponseType<FormTemplateFilterCountsResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> GetFilterCounts([FromQuery] FormTemplateFilterCountsHttpQuery query, CancellationToken ct) =>
        (await templates.CountAsync(query.Search, query.CategoryId, ct)).ToActionResult(this);

    [HttpPost("templates")]
    [Idempotent(Mode = IdempotencyMode.BufferedJson)]
    [ProducesResponseType<FormTemplateDetailResponse>(201)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(422)]
    [ProducesProblem(500)]
    public async Task<IActionResult> Create([FromBody] CreateFormTemplateHttpRequest request, CancellationToken ct)
    {
        var result = await templates.CreateAsync(new FormTemplateCreate(request.Name, request.CategoryId), ct);
        return result.IsSuccess ? StatusCode(StatusCodes.Status201Created, result.Value) : result.ToActionResult(this);
    }

    [HttpGet("templates/{id:guid}")]
    [ProducesResponseType<FormTemplateDetailResponse>(200)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> Get([FromRoute] Guid id, CancellationToken ct) =>
        (await templates.GetAsync(id, ct)).ToActionResult(this);

    [HttpGet("templates/{id:guid}/versions")]
    [ProducesResponseType<CursorResult<FormTemplateVersionResponse>>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> ListVersions([FromRoute] Guid id, [FromQuery] FormTemplateVersionsHttpQuery query, CancellationToken ct) =>
        (await templates.ListVersionsAsync(id, new FormTemplateVersionListRequest
        {
            After = query.After,
            Limit = query.Limit ?? CursorRequest.DefaultLimit,
        }, ct)).ToActionResult(this);

    [HttpPut("templates/{id:guid}/draft")]
    // Un formulario y hasta un catálogo por pregunta, cada uno con el tope de su propio guardado (E12 y E14).
    [RequestSizeLimit(FormLimits.MaxSaveRequestBytes + FormTemplateLimits.Catalogs * FormCatalogLimits.MaxSaveRequestBytes)]
    [ResponseVersion("Version")]
    [ProducesResponseType<VersionResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(500)]
    public async Task<IActionResult> SaveDraft([FromRoute] Guid id, [FromBody] SaveFormTemplateDraftHttpRequest request, CancellationToken ct) =>
        (await templates.SaveDraftAsync(id, new FormTemplateSaveDraft(request.Draft, request.CategoryId, request.Version), ct)).ToActionResult(this);

    [HttpPost("templates/{id:guid}/publication-checks")]
    [ProducesResponseType<FormTemplatePublicationCheckResponse>(200)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> CheckPublication([FromRoute] Guid id, CancellationToken ct) =>
        (await templates.CheckPublicationAsync(id, ct)).ToActionResult(this);

    [HttpPost("templates/{id:guid}/publish")]
    [ResponseVersion("Version")]
    [ProducesResponseType<FormTemplatePublishResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(500)]
    public async Task<IActionResult> Publish([FromRoute] Guid id, [FromBody] PublishFormTemplateHttpRequest request, CancellationToken ct) =>
        (await templates.PublishAsync(id, new FormTemplateTransition(request.Version, request.Reason), ct)).ToActionResult(this);

    [HttpPost("templates/{id:guid}/retire")]
    [ResponseVersion("Version")]
    [ProducesResponseType<VersionResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(500)]
    public async Task<IActionResult> Retire([FromRoute] Guid id, [FromBody] RetireFormTemplateHttpRequest request, CancellationToken ct) =>
        (await templates.RetireAsync(id, new FormTemplateTransition(request.Version, request.Reason), ct)).ToActionResult(this);

    [HttpGet("template-categories")]
    [ProducesResponseType<PagedResult<PlatformFormTemplateCategoryResponse>>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> ListCategories([FromQuery] FormLibraryCategoryHttpQuery query, CancellationToken ct) =>
        (await categories.ListAsync(new FormTemplateCategoryListRequest
        {
            Page = query.Page ?? PagedRequest.DefaultPage,
            PageSize = query.PageSize ?? PagedRequest.DefaultPageSize,
            Search = query.Search,
        }, ct)).ToActionResult(this);

    [HttpPost("template-categories")]
    [Idempotent(Mode = IdempotencyMode.BufferedJson)]
    [ProducesResponseType<PlatformFormTemplateCategoryResponse>(201)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(422)]
    [ProducesProblem(500)]
    public async Task<IActionResult> CreateCategory([FromBody] CreateFormTemplateCategoryHttpRequest request, CancellationToken ct)
    {
        var result = await categories.CreateAsync(new FormTemplateCategoriesWrite(request.Name, request.Reason), ct);
        return result.IsSuccess ? StatusCode(StatusCodes.Status201Created, result.Value) : result.ToActionResult(this);
    }

    [HttpPut("template-categories/{id:guid}")]
    [ResponseVersion("Version")]
    [ProducesResponseType<VersionResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(500)]
    public async Task<IActionResult> UpdateCategory([FromRoute] Guid id, [FromBody] UpdateFormTemplateCategoryHttpRequest request,
        CancellationToken ct) =>
        (await categories.UpdateAsync(id, new FormTemplateCategoriesWrite(request.Name, request.Reason, request.Version), ct)).ToActionResult(this);

    [HttpPost("template-categories/{id:guid}/move")]
    [ResponseVersion("Version")]
    [ProducesResponseType<VersionResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(500)]
    public async Task<IActionResult> MoveCategory([FromRoute] Guid id, [FromBody] MoveFormTemplateCategoryHttpRequest request,
        CancellationToken ct) =>
        (await categories.MoveAsync(id, new FormTemplateCategoryMove(request.Direction, request.Version, request.Reason), ct)).ToActionResult(this);

    [HttpDelete("template-categories/{id:guid}")]
    [ProducesResponseType(204)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(500)]
    public async Task<IActionResult> DeleteCategory([FromRoute] Guid id, [FromBody] DeleteFormTemplateCategoryHttpRequest request,
        CancellationToken ct) =>
        (await categories.DeleteAsync(id, new FormTemplateTransition(request.Version, request.Reason), ct)).ToActionResult(this);
}

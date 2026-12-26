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

/// <summary>
/// Carpetas de formularios y catálogos en dos niveles (E26). Separa las proyecciones de navegación (<c>menu</c>, <c>panel</c>,
/// <c>options</c>) de la administración (<c>forms.manage</c>). Un recurso ajeno o con <c>forms</c> apagada responde 404.
/// </summary>
[ApiController]
[Route("api/organization/forms/folders")]
[Tags("Forms Folders")]
[Access(Access.Business)]
[FeatureGate("forms")]
public sealed class BusinessFormFoldersController(
    IFormFolderQueryService queries,
    IFormFolderService folders,
    IFormFolderAssignmentService assignments) : ControllerBase
{
    [HttpGet("menu")]
    [ProducesResponseType<FormFolderMenuResponse>(200)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> GetMenu(CancellationToken ct) =>
        (await queries.GetMenuAsync(ct)).ToActionResult(this);

    [HttpGet("{id:guid}/panel")]
    [ProducesResponseType<FormFolderPanelResponse>(200)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> GetPanel([FromRoute] Guid id, CancellationToken ct) =>
        (await queries.GetPanelAsync(id, ct)).ToActionResult(this);

    [HttpGet("options")]
    [ProducesResponseType<PagedResult<FormFolderOptionRow>>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> ListOptions([FromQuery] FormFolderOptionsHttpQuery query, CancellationToken ct) =>
        (await queries.ListOptionsAsync(new ListFormFolderOptionsRequest
        {
            Page = query.Page ?? PagedRequest.DefaultPage,
            PageSize = query.PageSize ?? PagedRequest.DefaultPageSize,
            Search = query.Search,
            Scope = query.Scope,
            RootsOnly = query.RootsOnly ?? false,
            ExcludeFolderId = query.ExcludeFolderId,
            Ids = query.Ids,
        }, ct)).ToActionResult(this);

    [HttpGet("{id:guid}")]
    [HasPermission(Permissions.Forms.Manage)]
    [ProducesResponseType<FormFolderDetailResponse>(200)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> Get([FromRoute] Guid id, CancellationToken ct) =>
        (await queries.GetDetailAsync(id, ct)).ToActionResult(this);

    [HttpPost]
    [Idempotent]
    [HasPermission(Permissions.Forms.Manage)]
    [ProducesResponseType<FormFolderCreatedResponse>(201)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(422)]
    [ProducesProblem(500)]
    public async Task<IActionResult> Create([FromBody] CreateFormFolderHttpRequest request, CancellationToken ct) =>
        (await folders.CreateAsync(new CreateFormFolderRequest(
            request.Name, request.ParentFolderId, request.Icon, request.FormIds), ct))
        .ToCreatedResult(this, nameof(Get), created => new { id = created.Id });

    [HttpPut("{id:guid}")]
    [ResponseVersion("Version")]
    [HasPermission(Permissions.Forms.Manage)]
    [ProducesResponseType<VersionResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(500)]
    public async Task<IActionResult> Update([FromRoute] Guid id, [FromBody] UpdateFormFolderHttpRequest request, CancellationToken ct) =>
        (await folders.UpdateAsync(new UpdateFormFolderRequest(id, request.Name, request.Icon, request.IconSupplied, request.Version), ct))
        .ToActionResult(this);

    [HttpPut("{id:guid}/parent")]
    [ResponseVersion("Version")]
    [HasPermission(Permissions.Forms.Manage)]
    [ProducesResponseType<VersionResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(500)]
    public async Task<IActionResult> Move([FromRoute] Guid id, [FromBody] MoveFormFolderHttpRequest request, CancellationToken ct) =>
        (await folders.MoveAsync(new MoveFormFolderRequest(id, request.ParentFolderId, request.Icon, request.IconSupplied, request.Version), ct))
        .ToActionResult(this);

    [HttpDelete("{id:guid}")]
    [HasPermission(Permissions.Forms.Manage)]
    [ProducesResponseType(204)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(500)]
    public async Task<IActionResult> Delete([FromRoute] Guid id, [FromQuery] uint? version, CancellationToken ct) =>
        (await folders.DeleteAsync(new DeleteFormFolderRequest(id, version), ct)).ToActionResult(this);

    [HttpGet("{id:guid}/forms")]
    [HasPermission(Permissions.Forms.Manage)]
    [ProducesResponseType<PagedResult<FormFolderFormOptionRow>>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> ListForms([FromRoute] Guid id, [FromQuery] FormFolderFormsHttpQuery query, CancellationToken ct) =>
        (await queries.ListAssignableFormsAsync(new ListFormFolderFormsRequest
        {
            FolderId = id,
            Page = query.Page ?? PagedRequest.DefaultPage,
            PageSize = query.PageSize ?? PagedRequest.DefaultPageSize,
            Search = query.Search,
        }, ct)).ToActionResult(this);

    [HttpPut("{id:guid}/forms")]
    [ResponseVersion("Version")]
    [HasPermission(Permissions.Forms.Manage)]
    [ProducesResponseType<VersionResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(500)]
    public async Task<IActionResult> UpdateForms([FromRoute] Guid id, [FromBody] UpdateFormFolderFormsHttpRequest request, CancellationToken ct) =>
        (await assignments.UpdateFolderFormsAsync(
            new UpdateFormFolderFormsRequest(id, request.Version, request.AddFormIds, request.RemoveFormIds), ct))
        .ToActionResult(this);
}

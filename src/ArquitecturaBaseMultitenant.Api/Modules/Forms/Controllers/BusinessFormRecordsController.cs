using ArquitecturaBaseMultitenant.Api.Authorization;
using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.Files;
using ArquitecturaBaseMultitenant.Api.Modules.Forms.Contracts;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Api.Tenancy;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.AspNetCore.Mvc;
using Microsoft.FeatureManagement.Mvc;

namespace ArquitecturaBaseMultitenant.Api.Modules.Forms.Controllers;

/// <summary>
/// Respuestas de un formulario de la organización (E15): columnas, planilla, facetas, detalle con su navegación, exportación a Excel y
/// tablero con ajustes personales. Contrato publicado en la K1, y cada ruta conectada con su servicio: las columnas y la planilla, en la
/// B4; las facetas y sus opciones, en la B6; el detalle y su navegación, en la B7; el Excel, en la B8, y el tablero y sus ajustes, en la
/// B9.
/// Los <c>POST</c> solo leen y no llevan <c>[Idempotent]</c>; un formulario o respuesta ajenos o con <c>forms</c> apagada responden 404.
/// </summary>
[ApiController]
[Route("api/organization/forms")]
[Tags("Forms")]
[Access(Access.Business)]
[FeatureGate("forms")]
public sealed class BusinessFormRecordsController(IFormRecordQueryService records, IFormRecordExportService exports,
    IFormDashboardService dashboards, IStoredFileService files) : ControllerBase
{
    private const string Spreadsheet = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    [HttpGet("{id:guid}/records/columns")]
    [HasPermission(Permissions.Forms.RecordsRead)]
    [ProducesResponseType<FormRecordColumnsResponse>(200)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> GetColumns([FromRoute] Guid id, CancellationToken cancellationToken) =>
        (await records.GetColumnsAsync(id, cancellationToken)).ToActionResult(this);

    [HttpPost("{id:guid}/records/search")]
    [HasPermission(Permissions.Forms.RecordsRead)]
    [ProducesResponseType<PagedResult<FormRecordRowResponse>>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> Search([FromRoute] Guid id, [FromBody] SearchFormRecordsHttpRequest request,
        CancellationToken cancellationToken) =>
        (await records.SearchAsync(id, new SearchFormRecordsRequest
        {
            Page = request.Page ?? PagedRequest.DefaultPage,
            PageSize = request.PageSize ?? PagedRequest.DefaultPageSize,
            Sort = request.Sort,
            SortFieldId = request.SortFieldId,
            SortCatalogFieldId = request.SortCatalogFieldId,
            Filters = ToFilters(request.Filters),
        }, cancellationToken)).ToActionResult(this);

    [HttpPost("{id:guid}/records/facets")]
    [HasPermission(Permissions.Forms.RecordsRead)]
    [ProducesResponseType<FormRecordFacetsResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> GetFacets([FromRoute] Guid id, [FromBody] FormRecordFacetsHttpRequest request,
        CancellationToken cancellationToken) =>
        (await records.GetFacetsAsync(id, new FormRecordFacetsRequest(ToFilters(request.Filters), request.Dimensions),
            cancellationToken)).ToActionResult(this);

    [HttpPost("{id:guid}/records/facet-options")]
    [HasPermission(Permissions.Forms.RecordsRead)]
    [ProducesResponseType<PagedResult<FormRecordFacetOptionResponse>>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> ListFacetOptions([FromRoute] Guid id, [FromBody] FormRecordFacetOptionsHttpRequest request,
        CancellationToken cancellationToken) =>
        (await records.ListFacetOptionsAsync(id, new FormRecordFacetOptionsRequest
        {
            Page = request.Page ?? PagedRequest.DefaultPage,
            PageSize = request.PageSize ?? PagedRequest.DefaultPageSize,
            Search = request.Search,
            Dimension = request.Dimension,
            Filters = ToFilters(request.Filters),
        }, cancellationToken)).ToActionResult(this);

    [HttpGet("{id:guid}/records/{recordId:guid}")]
    [HasPermission(Permissions.Forms.RecordsRead)]
    [ProducesResponseType<FormRecordDetailResponse>(200)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> GetRecord([FromRoute] Guid id, [FromRoute] Guid recordId, CancellationToken cancellationToken) =>
        (await records.GetRecordAsync(id, recordId, cancellationToken)).ToActionResult(this);

    [HttpGet("{id:guid}/records/{recordId:guid}/files/{fileId:guid}/thumbnail")]
    [HasPermission(Permissions.Forms.RecordsRead)]
    [ProducesResponseType<byte[]>(200, "image/jpeg")]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> GetFileThumbnail([FromRoute] Guid id, [FromRoute] Guid recordId, [FromRoute] Guid fileId,
        CancellationToken cancellationToken) =>
        (await files.OpenAsync(StructuredAnswerRules.RecordFileUse, new(fileId, recordId, id), StoredFileVariant.Thumbnail,
            cancellationToken)).ToFileResult(this);

    [HttpGet("{id:guid}/records/{recordId:guid}/files/{fileId:guid}/content")]
    [HasPermission(Permissions.Forms.RecordsRead)]
    [ProducesResponseType<byte[]>(200, "application/octet-stream")]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> GetFileContent([FromRoute] Guid id, [FromRoute] Guid recordId, [FromRoute] Guid fileId,
        CancellationToken cancellationToken) =>
        (await files.OpenAsync(StructuredAnswerRules.RecordFileUse, new(fileId, recordId, id), StoredFileVariant.Content,
            cancellationToken)).ToFileResult(this);

    [HttpPost("{id:guid}/records/{recordId:guid}/navigation")]
    [HasPermission(Permissions.Forms.RecordsRead)]
    [ProducesResponseType<FormRecordNavigationResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> GetNavigation([FromRoute] Guid id, [FromRoute] Guid recordId,
        [FromBody] FormRecordNavigationHttpRequest request, CancellationToken cancellationToken) =>
        (await records.GetNavigationAsync(id, recordId, new SearchFormRecordsRequest
        {
            Sort = request.Sort,
            SortFieldId = request.SortFieldId,
            SortCatalogFieldId = request.SortCatalogFieldId,
            Filters = ToFilters(request.Filters),
        }, cancellationToken)).ToActionResult(this);

    [HttpPost("{id:guid}/records/export")]
    [HasPermission(Permissions.Forms.RecordsExport)]
    [ProducesResponseType<byte[]>(200, Spreadsheet)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(429)]
    [ProducesProblem(500)]
    [ProducesProblem(503)]
    public async Task<IActionResult> Export([FromRoute] Guid id, [FromBody] ExportFormRecordsHttpRequest request,
        CancellationToken cancellationToken) =>
        (await exports.ExportAsync(id, new ExportFormRecordsRequest(ToFilters(request.Filters), request.Sort, request.SortFieldId,
            request.SortCatalogFieldId, request.Columns, request.VisibleKeys, request.RowsPer), cancellationToken)).ToFileResult(this);

    [HttpPost("{id:guid}/records/dashboard")]
    [HasPermission(Permissions.Forms.RecordsRead)]
    [ProducesResponseType<FormDashboardResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> GetDashboard([FromRoute] Guid id, [FromBody] FormDashboardHttpRequest request,
        CancellationToken cancellationToken) =>
        (await dashboards.GetAsync(id, new FormDashboardRequest(ToFilters(request.Filters), request.Period), cancellationToken))
            .ToActionResult(this);

    [HttpGet("{id:guid}/dashboard-settings")]
    [HasPermission(Permissions.Forms.RecordsRead)]
    [ProducesResponseType<FormDashboardSettingsResponse>(200)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> GetDashboardSettings([FromRoute] Guid id, CancellationToken cancellationToken) =>
        (await dashboards.GetSettingsAsync(id, cancellationToken)).ToActionResult(this);

    [HttpPut("{id:guid}/dashboard-settings")]
    [HasPermission(Permissions.Forms.RecordsRead)]
    [ProducesResponseType(204)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> UpdateDashboardSettings([FromRoute] Guid id,
        [FromBody] UpdateFormDashboardSettingsHttpRequest request, CancellationToken cancellationToken) =>
        (await dashboards.UpdateSettingsAsync(id, new UpdateFormDashboardSettingsRequest(request.HiddenCards, request.CountBy),
            cancellationToken)).ToActionResult(this);

    // Los filtros del cuerpo, sin validar: los valida el servicio, que los comparte la planilla, los conteos, el Excel y el tablero.
    private static FormRecordFiltersInput? ToFilters(FormRecordFiltersHttpRequest? filters) => filters is null
        ? null
        : new FormRecordFiltersInput(
            filters.Search,
            filters.Companies,
            filters.Respondents?.Select(item => new FormRecordRespondentInput(item?.Kind, item?.Id)).ToArray(),
            filters.Versions,
            filters.Received is { } received ? new FormRecordReceivedInput(received.Preset, received.FromUtc, received.ToUtc) : null,
            filters.Conditions?.Select(item => item is null ? null : new FormRecordConditionInput(item.FieldId, item.Operator, item.Values))
                .ToArray());
}

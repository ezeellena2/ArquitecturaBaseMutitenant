using ArquitecturaBaseMultitenant.Api.Authorization;
using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.Files;
using ArquitecturaBaseMultitenant.Api.Idempotency;
using ArquitecturaBaseMultitenant.Api.Modules.Forms.Contracts;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Api.RequestContext;
using ArquitecturaBaseMultitenant.Api.Tenancy;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Models.Common;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.AspNetCore.Http.Timeouts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.FeatureManagement.Mvc;

namespace ArquitecturaBaseMultitenant.Api.Modules.Forms.Controllers;

/// <summary>
/// Los catálogos de la organización (E12): el listado, el detalle con sus opciones, guardar todo junto, la carga de una vez, la
/// exportación y la plantilla, y las fuentes con filtros. Un catálogo ajeno o con <c>forms</c> apagada responde 404, igual que uno
/// inexistente.
/// </summary>
[ApiController]
[Route("api/organization/forms/catalogs")]
[Tags("Forms Catalogs")]
[Access(Access.Business)]
[FeatureGate("forms")]
public sealed class BusinessFormCatalogsController(
    IFormCatalogService catalogs,
    IFormCatalogDeletionService deletion,
    IFormCatalogImportService imports,
    IFormCatalogSourceService sources,
    IFormFolderAssignmentService folderAssignments) : ControllerBase
{
    private const string Spreadsheet = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    private const long MaxImportRequestBytes = SpreadsheetLimits.MaxRequestBytes;

    [HttpGet]
    [HasPermission(Permissions.Forms.CatalogsRead)]
    [ProducesResponseType<PagedResult<FormCatalogRow>>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> List([FromQuery] FormCatalogListHttpQuery query, CancellationToken cancellationToken) =>
        (await catalogs.ListAsync(new ListFormCatalogsRequest
        {
            Page = query.Page ?? PagedRequest.DefaultPage,
            PageSize = query.PageSize ?? PagedRequest.DefaultPageSize,
            Search = query.Search,
            Sort = query.Sort,
            Source = query.Source,
            Status = query.Status,
            FolderId = query.FolderId,
            WithoutFolder = query.WithoutFolder ?? false,
        }, cancellationToken)).ToActionResult(this);

    [HttpGet("filter-counts")]
    [HasPermission(Permissions.Forms.CatalogsRead)]
    [ProducesResponseType<FormCatalogFilterCountsResponse>(200)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> GetFilterCounts(CancellationToken cancellationToken) =>
        (await catalogs.GetFilterCountsAsync(cancellationToken)).ToActionResult(this);

    [HttpPost]
    [Idempotent]
    [RequestSizeLimit(FormCatalogLimits.MaxSaveRequestBytes)]
    [HasPermission(Permissions.Forms.CatalogsManage)]
    [ProducesResponseType<FormCatalogCreatedResponse>(201)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(413)]
    [ProducesProblem(422)]
    [ProducesProblem(500)]
    public async Task<IActionResult> Create([FromBody] CreateFormCatalogHttpRequest request, CancellationToken cancellationToken) =>
        (await catalogs.CreateAsync(new CreateFormCatalogRequest(request.Name, request.Description, request.Source, request.ValueType,
            ToItems(request.Items), ToFilters(request.Filters), request.SampleMemberId, request.SampleContactId, ToFields(request.Fields),
            ToPresentation(request.Presentation)), cancellationToken))
        .ToCreatedResult(this, nameof(Get), created => new { id = created.Catalog.Id });

    [HttpGet("{id:guid}")]
    [HasPermission(Permissions.Forms.CatalogsRead)]
    [ProducesResponseType<FormCatalogResponse>(200)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> Get([FromRoute] Guid id, CancellationToken cancellationToken) =>
        (await catalogs.GetAsync(id, cancellationToken)).ToActionResult(this);

    [HttpGet("{id:guid}/folders")]
    [HasPermission(Permissions.Forms.CatalogsManage)]
    [ProducesResponseType<FormAssignedFoldersResponse>(200)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> GetFolders([FromRoute] Guid id, CancellationToken cancellationToken) =>
        (await folderAssignments.GetCatalogFoldersAsync(id, cancellationToken)).ToActionResult(this);

    [HttpPut("{id:guid}/folders")]
    [HasPermission(Permissions.Forms.CatalogsManage)]
    [ProducesResponseType<FormAssignedFoldersResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(500)]
    public async Task<IActionResult> UpdateFolders([FromRoute] Guid id, [FromBody] UpdateAssignedFoldersHttpRequest request,
        CancellationToken cancellationToken) =>
        (await folderAssignments.UpdateCatalogFoldersAsync(new UpdateAssignedFoldersRequest(id, request.Revision, request.FolderIds), cancellationToken))
        .ToActionResult(this);

    [HttpGet("{id:guid}/deletion")]
    [HasPermission(Permissions.Forms.CatalogsManage)]
    [ProducesResponseType<FormCatalogDeletionResponse>(200)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> GetDeletion([FromRoute] Guid id, CancellationToken ct) =>
        (await deletion.GetAsync(id, ct)).ToActionResult(this);

    [HttpDelete("{id:guid}/deletion")]
    [HasPermission(Permissions.Forms.CatalogsManage)]
    [ProducesResponseType(204)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(500)]
    public async Task<IActionResult> Delete([FromRoute] Guid id, [FromQuery, BindRequired] uint version, CancellationToken ct) =>
        (await deletion.DeleteAsync(id, version, ct)).ToActionResult(this);

    [HttpPut("{id:guid}")]
    [ResponseVersion("Version")]
    [RequestSizeLimit(FormCatalogLimits.MaxSaveRequestBytes)]
    [HasPermission(Permissions.Forms.CatalogsManage)]
    [ProducesResponseType<FormCatalogUpdatedResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(413)]
    [ProducesProblem(500)]
    public async Task<IActionResult> Update([FromRoute] Guid id, [FromBody] UpdateFormCatalogHttpRequest request,
        CancellationToken cancellationToken) =>
        (await catalogs.UpdateAsync(new UpdateFormCatalogRequest(id, request.Name, request.Description, request.IsActive, request.Version,
            ToItems(request.Items), request.Moves?.Select(move => move is null ? null! : new FormCatalogMoveInput(move.ItemId, move.Direction)).ToArray(),
            request.Sort is null ? null : new FormCatalogItemSortInput(request.Sort.Column, request.Sort.Descending), request.DeleteItems,
            ToFilters(request.Filters), request.SampleMemberId, request.SampleContactId, ToFields(request.Fields),
            ToPresentation(request.Presentation), request.ConfirmedFieldRemovals), cancellationToken)).ToActionResult(this);

    [HttpPost("{id:guid}/approval")]
    [HasPermission(Permissions.Forms.CatalogsManage)]
    [ResponseVersion("Version")]
    [ProducesResponseType<VersionResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(500)]
    public async Task<IActionResult> Approve([FromRoute] Guid id, [FromBody] ApproveProposedCatalogHttpRequest request, CancellationToken ct) =>
        (await catalogs.ApproveAsync(id, request.Version, ct)).ToActionResult(this, result => new VersionResponse(result.Version));

    [HttpDelete("{id:guid}")]
    [HasPermission(Permissions.Forms.CatalogsManage)]
    [ProducesResponseType(204)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(500)]
    public async Task<IActionResult> DiscardProposal([FromRoute] Guid id, [FromQuery, BindRequired] uint version, CancellationToken ct) =>
        (await catalogs.DiscardProposalAsync(new DiscardFormCatalogProposalRequest(id, version), ct)).ToActionResult(this);

    [HttpGet("{id:guid}/items")]
    [HasPermission(Permissions.Forms.CatalogsRead)]
    [ProducesResponseType<PagedResult<FormCatalogItemRow>>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> ListItems([FromRoute] Guid id, [FromQuery] FormCatalogItemListHttpQuery query,
        CancellationToken cancellationToken) =>
        (await catalogs.ListItemsAsync(id, new ListFormCatalogItemsRequest
        {
            Page = query.Page ?? PagedRequest.DefaultPage,
            PageSize = query.PageSize ?? PagedRequest.DefaultPageSize,
            Search = query.Search,
            Status = query.Status,
            Ids = query.Ids,
        }, cancellationToken)).ToActionResult(this);

    /// <summary>Los formularios que usan el catálogo (E14, §5): pide <c>forms.read</c>, porque da nombres de formularios.</summary>
    [HttpGet("{id:guid}/used-by")]
    [HasPermission(Permissions.Forms.Read)]
    [ProducesResponseType<PagedResult<FormCatalogUsedByRow>>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> ListUsedBy([FromRoute] Guid id, [FromQuery] FormCatalogUsedByHttpQuery query,
        CancellationToken cancellationToken) =>
        (await catalogs.ListUsedByAsync(id, new CatalogUsedByRequest
        {
            Page = query.Page ?? PagedRequest.DefaultPage,
            PageSize = query.PageSize ?? PagedRequest.DefaultPageSize,
            Search = query.Search,
            Sort = query.Sort,
        }, cancellationToken)).ToActionResult(this);

    [HttpPost("{id:guid}/imports/previews")]
    [LongRunningStatements]
    [FormCatalogFileSlot(FormWorkLeaseKind.Preview)]
    [RequestTimeout(FormCatalogFileSlotAttribute.TimeoutPolicy)]
    [RequestSizeLimit(MaxImportRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxImportRequestBytes)]
    [Consumes("multipart/form-data")]
    [ResponseVersion("Version")]
    [HasPermission(Permissions.Forms.CatalogsManage)]
    [ProducesResponseType<FormCatalogImportPreviewResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(408)]
    [ProducesProblem(409)]
    [ProducesProblem(413)]
    [ProducesProblem(429)]
    [ProducesProblem(500)]
    public async Task<IActionResult> PreviewImport([FromRoute] Guid id, [FromForm] FormCatalogImportPreviewHttpRequest request,
        CancellationToken cancellationToken) =>
        (await imports.PreviewAsync(new FormCatalogImportPreviewRequest
        {
            CatalogId = id,
            FileName = request.File?.FileName,
            Content = request.File?.OpenReadStream(),
            Source = request.Source,
            Mode = request.Mode,
            Version = request.Version,
            Page = request.Page ?? PagedRequest.DefaultPage,
            PageSize = request.PageSize ?? PagedRequest.DefaultPageSize,
        }, cancellationToken)).ToActionResult(this);

    [HttpPost("{id:guid}/imports")]
    [LongRunningStatements]
    [Idempotent]
    [FormCatalogFileSlot(FormWorkLeaseKind.Apply)]
    [RequestTimeout(FormCatalogFileSlotAttribute.TimeoutPolicy)]
    [RequestSizeLimit(MaxImportRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxImportRequestBytes)]
    [Consumes("multipart/form-data")]
    [HasPermission(Permissions.Forms.CatalogsManage)]
    [ProducesResponseType<VersionResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(408)]
    [ProducesProblem(409)]
    [ProducesProblem(413)]
    [ProducesProblem(422)]
    [ProducesProblem(429)]
    [ProducesProblem(500)]
    public async Task<IActionResult> ApplyImport([FromRoute] Guid id, [FromForm] ApplyFormCatalogImportHttpRequest request,
        CancellationToken cancellationToken) =>
        (await imports.ApplyAsync(new ApplyFormCatalogImportRequest(id, request.File?.FileName, request.File?.OpenReadStream(), request.Mode,
            request.Sha256, request.Version, request.SkipErrorRows, request.ConfirmedDeactivations)
        { Source = request.Source },
            cancellationToken)).ToActionResult(this);

    [HttpGet("{id:guid}/export")]
    [LongRunningStatements]
    [RequestTimeout(FormCatalogFileSlotAttribute.TimeoutPolicy)]
    [HasPermission(Permissions.Forms.CatalogsRead)]
    [ProducesResponseType<byte[]>(200, Spreadsheet)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(408)]
    [ProducesProblem(409)]
    [ProducesProblem(429)]
    [ProducesProblem(500)]
    public async Task<IActionResult> Export([FromRoute] Guid id, CancellationToken cancellationToken) =>
        (await imports.ExportAsync(id, cancellationToken)).ToFileResult(this);

    [HttpGet("template")]
    [HasPermission(Permissions.Forms.CatalogsRead)]
    [ProducesResponseType<byte[]>(200, Spreadsheet)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> GetTemplate([FromQuery] FormCatalogTemplateHttpQuery query, CancellationToken cancellationToken) =>
        (await imports.GetTemplateAsync(new FormCatalogTemplateRequest(query.ValueType, query.CatalogId), cancellationToken)).ToFileResult(this);

    [HttpGet("sources/members")]
    [HasPermission(Permissions.Forms.CatalogsManage)]
    [ProducesResponseType<FormCatalogSourceResponse>(200)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> GetMembersSource(CancellationToken cancellationToken) =>
        (await sources.GetMembersSourceAsync(cancellationToken)).ToActionResult(this);

    [HttpGet("sources/members/roles")]
    [HasPermission(Permissions.Forms.CatalogsManage)]
    [ProducesResponseType<PagedResult<FormCatalogReference>>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> ListRoles([FromQuery] FormCatalogLookupHttpQuery query, CancellationToken cancellationToken) =>
        (await sources.ListRolesAsync(ToLookups(query), cancellationToken)).ToActionResult(this);

    [HttpGet("sources/members/companies")]
    [HasPermission(Permissions.Forms.CatalogsManage)]
    [ProducesResponseType<PagedResult<FormCatalogReference>>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> ListCompanies([FromQuery] FormCatalogLookupHttpQuery query, CancellationToken cancellationToken) =>
        (await sources.ListCompaniesAsync(ToLookups(query), cancellationToken)).ToActionResult(this);

    [HttpGet("sources/contacts/tags")]
    [HasPermission(Permissions.Forms.CatalogsManage)]
    [ProducesResponseType<PagedResult<FormCatalogTagRow>>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> ListContactTags([FromQuery] FormCatalogLookupHttpQuery query, CancellationToken cancellationToken) =>
        (await sources.ListContactTagsAsync(ToLookups(query), cancellationToken)).ToActionResult(this);

    [HttpGet("sample-members")]
    [HasPermission(Permissions.Forms.CatalogsRead)]
    [ProducesResponseType<PagedResult<FormCatalogSampleMemberRow>>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> ListSampleMembers([FromQuery] FormCatalogSampleHttpQuery query, CancellationToken cancellationToken) =>
        (await sources.ListSampleMembersAsync(ToLookups(query), cancellationToken)).ToActionResult(this);

    [HttpGet("sample-contacts")]
    [HasPermission(Permissions.Forms.CatalogsRead)]
    [ProducesResponseType<FormCatalogSampleContactsResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> ListSampleContacts([FromQuery] FormCatalogSampleHttpQuery query, CancellationToken cancellationToken) =>
        (await sources.ListSampleContactsAsync(ToLookups(query), cancellationToken)).ToActionResult(this);

    [HttpPost("previews")]
    [HasPermission(Permissions.Forms.CatalogsRead)]
    [ProducesResponseType<FormCatalogPreviewResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> Preview([FromBody] FormCatalogPreviewHttpRequest request, CancellationToken cancellationToken) =>
        (await sources.PreviewAsync(new FormCatalogPreviewRequest(request.Source, ToFilters(request.Filters), request.SampleMemberId,
            request.SampleContactId), cancellationToken)).ToActionResult(this);

    /// <summary>«Como si lo recibiera» de una pregunta con filtros por destinatario sin guardar (E16, B9): no escribe ni toma bloqueos.</summary>
    [HttpPost("{id:guid}/offer-previews")]
    [HasPermission(Permissions.Forms.CatalogsRead)]
    [ProducesResponseType<FormCatalogOfferPreviewResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> PreviewOffer([FromRoute] Guid id, [FromBody] FormCatalogOfferPreviewHttpRequest request,
        CancellationToken cancellationToken) =>
        (await sources.PreviewOfferAsync(new FormCatalogOfferPreviewRequest(id, request.SampleMemberId, request.Multiple,
            FormRecipientFilterHttpInput.ToInputs(request.Filters),
            request.Presentation is null ? null : new FormCatalogPresentationDetail(request.Presentation.Title ?? [], request.Presentation.Description ?? [])),
            cancellationToken)).ToActionResult(this);

    /// <summary>El máximo por persona y las personas sin el dato, con los filtros sin guardar (E16, B9, precisión 7): no escribe.</summary>
    [HttpPost("{id:guid}/offer-maximums")]
    [HasPermission(Permissions.Forms.CatalogsRead)]
    [ProducesResponseType<FormCatalogOfferMaximumsResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> GetOfferMaximums([FromRoute] Guid id, [FromBody] FormCatalogOfferMaximumsHttpRequest request,
        CancellationToken cancellationToken) =>
        (await sources.GetOfferMaximumsAsync(new FormCatalogOfferMaximumsRequest(id, request.Multiple,
            FormRecipientFilterHttpInput.ToInputs(request.Filters)), cancellationToken)).ToActionResult(this);

    private static ListFormCatalogLookupsRequest ToLookups(FormCatalogLookupHttpQuery query) => new()
    {
        Page = query.Page ?? PagedRequest.DefaultPage,
        PageSize = query.PageSize ?? PagedRequest.DefaultPageSize,
        Search = query.Search,
        Sort = query.Sort,
        Ids = (query as FormCatalogSampleHttpQuery)?.Ids,
    };

    private static FormCatalogItemInput[]? ToItems(IReadOnlyList<FormCatalogItemHttpInput>? items) =>
        items?.Select(item => item is null ? null! : new FormCatalogItemInput(item.ItemId, item.LocalId, item.Code, item.Text, item.Detail,
            item.Value, item.IsActive, item.Fields)).ToArray();

    private static FormCatalogFieldInput[]? ToFields(IReadOnlyList<FormCatalogFieldHttpInput>? fields) =>
        fields?.Select(field => field is null ? null! : new FormCatalogFieldInput(field.Id, field.LocalId, field.Key, field.Name, field.Type,
            field.SourceCatalogId, field.Required, field.Unique, field.MaxLength, field.Min, field.Max, field.Role)).ToArray();

    private static FormCatalogPresentationInput? ToPresentation(FormCatalogPresentationHttpInput? presentation) =>
        presentation is null ? null : new(presentation.Title, presentation.Description);

    private static FormCatalogFiltersInput? ToFilters(FormCatalogFiltersHttpInput? filters) => filters is null
        ? null
        : new(filters.SourceVersion,
            filters.Conditions?.Select(condition => condition is null ? null! : new FormCatalogConditionInput(condition.Column,
                condition.Operator, condition.Values)).ToArray(),
            filters.ExcludeRecipient, filters.Detail,
            filters.Sort is null ? null : new FormCatalogFilterSortInput(filters.Sort.Column, filters.Sort.Descending));
}

using ArquitecturaBaseMultitenant.Api.Authorization;
using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.Files;
using ArquitecturaBaseMultitenant.Api.Idempotency;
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
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.AspNetCore.Mvc;
using Microsoft.FeatureManagement.Mvc;

namespace ArquitecturaBaseMultitenant.Api.Modules.Forms.Controllers;

/// <summary>Contrato de carga en la app y lectura de respuestas propias. La K1 publica las rutas antes de conectar sus servicios.</summary>
[ApiController]
[Route("api/organization/forms")]
[Tags("Forms")]
[Access(Access.Business)]
[FeatureGate("forms")]
[HasPermission(Permissions.Forms.RecordsCreate)]
public sealed partial class BusinessFormEntryController(IFormEntryService entry, IFormEntrySubmitService submissions,
    IFormRecordQueryService records, IStoredFileService files, IFormRecordPdfService pdf, IFormRecordVoidService voids) : ControllerBase
{
    [HttpGet("entry")]
    [ProducesResponseType<PagedResult<FormEntryListItemResponse>>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> List([FromQuery] FormEntryListHttpQuery query, CancellationToken ct) =>
        (await entry.ListAsync(new ListFormEntriesRequest
        {
            Page = query.Page ?? PagedRequest.DefaultPage,
            PageSize = query.PageSize ?? PagedRequest.DefaultPageSize,
            Search = query.Search,
            Sort = query.Sort,
            Status = query.Status,
        }, ct)).ToActionResult(this);

    [HttpGet("{id:guid}/entry")]
    [ProducesResponseType<FormEntryResponse>(200)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(500)]
    public async Task<IActionResult> GetEntry([FromRoute] Guid id, CancellationToken ct) =>
        (await entry.GetEntryAsync(id, ct)).ToActionResult(this);

    [HttpGet("{id:guid}/entry/questions/{fieldId:guid}/options")]
    [ProducesResponseType<PagedResult<FormEntryOptionResponse>>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(500)]
    public async Task<IActionResult> ListOptions([FromRoute] Guid id, [FromRoute] Guid fieldId,
        [FromQuery] FormEntryOptionsHttpQuery query, CancellationToken ct) =>
        (await entry.ListOptionsAsync(id, fieldId, new FormEntryOptionsRequest
        {
            Page = query.Page ?? PagedRequest.DefaultPage,
            PageSize = query.PageSize ?? FormEntryOptionsRequest.Size,
            Search = query.Search,
            DependsOn = query.DependsOn,
        }, ct)).ToActionResult(this);

    [HttpPost("{id:guid}/records")]
    [FormsEntryUploadSlot]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(FormsEntryUploadSlotAttribute.MaxMultipartBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = FormsEntryUploadSlotAttribute.MaxMultipartBytes)]
    [IdempotencyDurable(RememberMalformedMultipart = true)]
    [Idempotent(Mode = IdempotencyMode.DurableReference)]
    [ProducesResponseType<FormEntrySubmittedResponse>(201)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(413)]
    [ProducesProblem(422)]
    [ProducesProblem(429)]
    [ProducesProblem(500)]
    public async Task<IActionResult> Submit([FromRoute] Guid id, [FromForm] FormEntrySubmitHttpRequest request, CancellationToken ct)
    {
        var files = Request.Form.Files.Select(file =>
            new FormEntryFileInput(file.Name, file.FileName, file.ContentType, file.Length, file.OpenReadStream)).ToArray();
        return (await submissions.SubmitAsync(id, new FormEntrySubmitRequest(request.VersionId, request.Answers, files), ct))
            .ToReferencedResult(this);
    }

    [HttpGet("{id:guid}/own-records/columns")]
    [ProducesResponseType<FormRecordColumnsResponse>(200)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> GetOwnColumns([FromRoute] Guid id, CancellationToken ct) =>
        (await records.GetColumnsAsync(id, ct, FormRecordReadScope.Own)).ToActionResult(this);

    [HttpPost("{id:guid}/own-records/search")]
    [ProducesResponseType<PagedResult<FormRecordRowResponse>>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> SearchOwn([FromRoute] Guid id, [FromBody] SearchFormRecordsHttpRequest request, CancellationToken ct) =>
        (await records.SearchAsync(id, request.ToRequest(), ct, FormRecordReadScope.Own)).ToActionResult(this);

    [HttpPost("{id:guid}/own-records/facets")]
    [ProducesResponseType<FormRecordFacetsResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> GetOwnFacets([FromRoute] Guid id, [FromBody] FormRecordFacetsHttpRequest request, CancellationToken ct) =>
        (await records.GetFacetsAsync(id, new FormRecordFacetsRequest(request.Filters.ToFilters(), request.Dimensions), ct,
            FormRecordReadScope.Own)).ToActionResult(this);

    [HttpPost("{id:guid}/own-records/facet-options")]
    [ProducesResponseType<PagedResult<FormRecordFacetOptionResponse>>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> ListOwnFacetOptions([FromRoute] Guid id, [FromBody] FormRecordFacetOptionsHttpRequest request, CancellationToken ct) =>
        (await records.ListFacetOptionsAsync(id, request.ToRequest(), ct, FormRecordReadScope.Own)).ToActionResult(this);

    [HttpGet("{id:guid}/own-records/{recordId:guid}")]
    [ProducesResponseType<FormRecordDetailResponse>(200)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> GetOwnRecord([FromRoute] Guid id, [FromRoute] Guid recordId, CancellationToken ct) =>
        (await records.GetRecordAsync(id, recordId, ct, FormRecordReadScope.Own)).ToActionResult(this);

    [HttpPost("{id:guid}/own-records/{recordId:guid}/navigation")]
    [ProducesResponseType<FormRecordNavigationResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> GetOwnNavigation([FromRoute] Guid id, [FromRoute] Guid recordId,
        [FromBody] FormRecordNavigationHttpRequest request, CancellationToken ct) =>
        (await records.GetNavigationAsync(id, recordId, request.ToRequest(), ct, FormRecordReadScope.Own)).ToActionResult(this);

    [HttpGet("{id:guid}/own-records/{recordId:guid}/files/{fileId:guid}/thumbnail")]
    [ProducesResponseType<byte[]>(200, "image/jpeg")]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> GetOwnFileThumbnail([FromRoute] Guid id, [FromRoute] Guid recordId, [FromRoute] Guid fileId,
        CancellationToken ct) => await OpenOwnFileAsync(id, recordId, fileId, StoredFileVariant.Thumbnail, ct);

    [HttpGet("{id:guid}/own-records/{recordId:guid}/files/{fileId:guid}/content")]
    [ProducesResponseType<byte[]>(200, "application/octet-stream")]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> GetOwnFileContent([FromRoute] Guid id, [FromRoute] Guid recordId, [FromRoute] Guid fileId,
        CancellationToken ct) => await OpenOwnFileAsync(id, recordId, fileId, StoredFileVariant.Content, ct);

    private async Task<IActionResult> OpenOwnFileAsync(Guid id, Guid recordId, Guid fileId, StoredFileVariant variant, CancellationToken ct) =>
        (await files.OpenAsync(StructuredAnswerRules.RecordFileUse, new(fileId, recordId, id) { OwnResourceOnly = true }, variant, ct))
            .ToFileResult(this);
}

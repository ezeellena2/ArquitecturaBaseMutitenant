using ArquitecturaBaseMultitenant.Api.Authorization;
using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.Files;
using ArquitecturaBaseMultitenant.Api.Hosting;
using ArquitecturaBaseMultitenant.Api.Idempotency;
using ArquitecturaBaseMultitenant.Api.Modules.Forms.Contracts;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Api.Tenancy;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Common;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.AspNetCore.Mvc;
using Microsoft.FeatureManagement.Mvc;

namespace ArquitecturaBaseMultitenant.Api.Modules.Forms.Controllers;

[ApiController]
[Route("api/organization/forms/documents")]
[Tags("Forms")]
[Access(Access.Business)]
[FeatureGate("forms")]
[HasPermission(Permissions.Forms.RecordsRead)]
public sealed class BusinessFormDocumentsController(IFormDocumentQueryService documents, IStoredFileService files,
    IFormDocumentReviewService review, IFormDocumentLifecycleService lifecycle, IFormDocumentRecordService records,
    IFormDocumentReclassificationService reclassification, IFormDocumentAuthoringService authoring) : ControllerBase
{
    [HttpPost("search")]
    [NoStore]
    [ProducesResponseType<PagedResult<FormDocumentRowResponse>>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> Search([FromBody] FormDocumentFiltersHttpRequest request, CancellationToken ct) =>
        (await documents.SearchAsync(request.ToApplication(), ct)).ToActionResult(this);

    [HttpPost("facets")]
    [NoStore]
    [ProducesResponseType<FormDocumentFacetsResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> Facets([FromBody] FormDocumentFiltersHttpRequest request, CancellationToken ct) =>
        (await documents.CountAsync(request.ToApplication(), ct)).ToActionResult(this);

    [HttpPost("options/senders")]
    [NoStore]
    [ProducesResponseType<PagedResult<FormDocumentSenderOptionResponse>>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> ListSenders([FromBody] FormDocumentSenderOptionsHttpRequest request, CancellationToken ct) =>
        (await documents.ListSendersAsync(new FormDocumentSenderOptionsRequest
        {
            Page = request.Page ?? PagedRequest.DefaultPage,
            PageSize = request.PageSize ?? PagedRequest.DefaultPageSize,
            Search = request.Search,
        }, ct)).ToActionResult(this);

    [HttpGet("{id:guid}")]
    [NoStore]
    [ProducesResponseType<FormDocumentDetailResponse>(200)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> Get([FromRoute] Guid id, CancellationToken ct) =>
        (await documents.FindAsync(id, ct)).ToActionResult(this);

    [HttpGet("{id:guid}/content")]
    [NoStore]
    [ProducesResponseType<byte[]>(200, "application/octet-stream")]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> DownloadContent([FromRoute] Guid id, CancellationToken ct)
    {
        var file = await documents.FindFileIdAsync(id, ct);
        if (file.IsFailure) return file.ToActionResult(this);
        return (await files.OpenAsync(FormDocument.FileUse, new(file.Value, id), StoredFileVariant.Content, ct)).ToFileResult(this);
    }

    [HttpPut("{id:guid}")]
    [ResponseVersion("Version")]
    [ProducesResponseType<VersionResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(500)]
    public async Task<IActionResult> Update([FromRoute] Guid id, [FromBody] SaveFormDocumentHttpRequest request, CancellationToken ct) =>
        (await review.SaveAsync(id, request.Version, request.Values, ct)).ToActionResult(this);

    [HttpPost("{id:guid}/reading")]
    [FeatureGate("assistant")]
    [ResponseVersion("Version")]
    [ProducesResponseType<VersionResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(500)]
    public async Task<IActionResult> ReadAgain([FromRoute] Guid id, [FromBody] ReadFormDocumentHttpRequest request, CancellationToken ct) =>
        (await reclassification.ReclassifyAsync(id, request.FormId, request.Version, ct)).ToActionResult(this);

    [HttpPost("{id:guid}/discard")]
    [ResponseVersion("Version")]
    [ProducesResponseType<VersionResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(500)]
    public async Task<IActionResult> Discard([FromRoute] Guid id, [FromBody] ChangeFormDocumentHttpRequest request,
        CancellationToken ct) => (await lifecycle.DiscardAsync(id, request.Version, ct)).ToActionResult(this);

    [HttpPost("{id:guid}/reopen")]
    [ResponseVersion("Version")]
    [ProducesResponseType<VersionResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(500)]
    public async Task<IActionResult> Reopen([FromRoute] Guid id, [FromBody] ChangeFormDocumentHttpRequest request,
        CancellationToken ct) => (await lifecycle.ReopenAsync(id, request.Version, ct)).ToActionResult(this);

    [HttpPost("{id:guid}/record")]
    [FormsEntryUploadSlot]
    [Consumes("application/json", "multipart/form-data")]
    [RequestSizeLimit(FormsEntryUploadSlotAttribute.MaxMultipartBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = FormsEntryUploadSlotAttribute.MaxMultipartBytes)]
    [IdempotencyDurable(RememberMalformedMultipart = true)]
    [Idempotent(Mode = IdempotencyMode.DurableReference)]
    [ResponseVersion("Version")]
    [ProducesResponseType<FormDocumentRecordedResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(413)]
    [ProducesProblem(422)]
    [ProducesProblem(429)]
    [ProducesProblem(500)]
    public async Task<IActionResult> Record([FromRoute] Guid id, CancellationToken ct)
    {
        var request = await FormDocumentRecordRequestReader.ReadAsync(Request, ct);
        if (request.IsFailure) return Result.Failure(request.Error).ToActionResult(this);
        return (await records.RecordAsync(id, request.Value, ct)).ToReferencedResult(this);
    }

    [HttpPost("{id:guid}/form-proposal")]
    [FeatureGate("assistant")]
    [HasPermission(Permissions.Forms.Manage)]
    [ProducesResponseType<FormDocumentBuildProposalResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(500)]
    [ProducesProblem(503)]
    public async Task<IActionResult> ProposeForm([FromRoute] Guid id, CancellationToken ct) =>
        (await authoring.ProposeAsync(id, ct)).ToActionResult(this);

    [HttpPost("{id:guid}/form-drafts")]
    [FeatureGate("assistant")]
    [HasPermission(Permissions.Forms.Manage)]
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
    public async Task<IActionResult> CreateDraft([FromRoute] Guid id, [FromBody] CreateFormDocumentDraftHttpRequest request,
        CancellationToken ct) =>
        (await authoring.CreateAsync(id, new(request.ProposalId, request.TemplateId, request.Name, request.Prefix, request.FolderId), ct))
            .ToReferencedResult(this);
}

using ArquitecturaBaseMultitenant.Api.Authorization;
using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.Hosting;
using ArquitecturaBaseMultitenant.Api.Idempotency;
using ArquitecturaBaseMultitenant.Api.Modules.Forms.Contracts;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Api.Tenancy;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.AspNetCore.Mvc;
using Microsoft.FeatureManagement.Mvc;

namespace ArquitecturaBaseMultitenant.Api.Modules.Forms.Controllers;

/// <summary>
/// Los formularios de la organización (E14): el listado, el alta y el borrador (B3), comprobar y publicar en WhatsApp, consultar o
/// resolver una publicación (B5) y abrir la vista oficial (B7). El ciclo de vida (E17): dar de baja (B3), borrar (B5) y copiar (B6) ya
/// están conectadas; lo que muestran los diálogos responde 501 hasta que B12 lo conecte con su servicio. Un formulario ajeno o con
/// <c>forms</c> apagada responde 404, igual que uno inexistente.
/// </summary>
[ApiController]
[Route("api/organization/forms")]
[Tags("Forms")]
[Access(Access.Business)]
[FeatureGate("forms")]
public sealed class BusinessFormsController(IFormDefinitionService forms, IFormPublicationService publications) : ControllerBase
{
    [HttpGet]
    [HasPermission(Permissions.Forms.Read)]
    [ProducesResponseType<PagedResult<FormSummaryResponse>>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    [ProducesProblem(501)]
    public async Task<IActionResult> List([FromQuery] FormListHttpQuery query, CancellationToken cancellationToken) =>
        (await forms.ListAsync(new ListFormsRequest
        {
            Page = query.Page ?? PagedRequest.DefaultPage,
            PageSize = query.PageSize ?? PagedRequest.DefaultPageSize,
            Sort = query.Sort,
            Search = query.Search,
            Status = query.Status,
        }, cancellationToken)).ToActionResult(this);

    [HttpGet("overview")]
    [HasPermission(Permissions.Forms.RecordsRead)]
    [ProducesResponseType<PagedResult<FormOverviewResponse>>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> ListOverview([FromQuery] FormOverviewHttpQuery query, CancellationToken cancellationToken) =>
        (await forms.ListOverviewAsync(new ListFormOverviewRequest
        {
            Page = query.Page ?? PagedRequest.DefaultPage,
            PageSize = query.PageSize ?? PagedRequest.DefaultPageSize,
            Sort = query.Sort,
            Search = query.Search,
            Status = query.Status,
        }, cancellationToken)).ToActionResult(this);

    [HttpGet("filter-counts")]
    [HasPermission(Permissions.Forms.Read)]
    [ProducesResponseType<FormFilterCountsResponse>(200)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    [ProducesProblem(501)]
    public async Task<IActionResult> GetFilterCounts(CancellationToken cancellationToken) =>
        (await forms.GetFilterCountsAsync(cancellationToken)).ToActionResult(this);

    [HttpPost]
    [Idempotent]
    [RequestSizeLimit(FormLimits.MaxSaveRequestBytes)]
    [HasPermission(Permissions.Forms.Manage)]
    [ProducesResponseType<FormDetailResponse>(201)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(413)]
    [ProducesProblem(422)]
    [ProducesProblem(500)]
    [ProducesProblem(501)]
    public async Task<IActionResult> Create([FromBody] CreateFormHttpRequest request, CancellationToken cancellationToken) =>
        (await forms.CreateAsync(new CreateFormRequest(request.Name, request.Prefix, request.Audience, request.SubmitLabel,
            ToQuestions(request.Questions), ToTitles(request.Titles)), cancellationToken))
        .ToCreatedResult(this, nameof(Get), created => new { id = created.Id });

    [HttpGet("{id:guid}")]
    [HasPermission(Permissions.Forms.Read)]
    [ProducesResponseType<FormDetailResponse>(200)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    [ProducesProblem(501)]
    public async Task<IActionResult> Get([FromRoute] Guid id, CancellationToken cancellationToken) =>
        (await forms.GetAsync(id, cancellationToken)).ToActionResult(this);

    [HttpPut("{id:guid}/draft")]
    [ResponseVersion("Version")]
    [RequestSizeLimit(FormLimits.MaxSaveRequestBytes)]
    [HasPermission(Permissions.Forms.Manage)]
    [ProducesResponseType<FormDraftUpdatedResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(413)]
    [ProducesProblem(500)]
    [ProducesProblem(501)]
    public async Task<IActionResult> UpdateDraft([FromRoute] Guid id, [FromBody] UpdateFormDraftHttpRequest request,
        CancellationToken cancellationToken) =>
        (await forms.UpdateDraftAsync(new UpdateFormDraftRequest(id, request.Name, request.Prefix, request.Audience,
            request.SubmitLabel, ToQuestions(request.Questions), ToTitles(request.Titles), request.Version),
            cancellationToken)).ToActionResult(this);

    [HttpPost("{id:guid}/publication-checks")]
    [HasPermission(Permissions.Forms.Publish)]
    [ProducesResponseType<PublicationCheckResponse>(200)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    [ProducesProblem(501)]
    public async Task<IActionResult> CheckPublication([FromRoute] Guid id, CancellationToken cancellationToken) =>
        (await publications.CheckAsync(id, cancellationToken)).ToActionResult(this);

    [HttpPost("{id:guid}/publications")]
    [Idempotent]
    [HasPermission(Permissions.Forms.Publish)]
    [ProducesResponseType<FormPublicationAcceptedResponse>(202)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(422)]
    [ProducesProblem(500)]
    [ProducesProblem(501)]
    [ProducesProblem(503)]
    public async Task<IActionResult> CreatePublication([FromRoute] Guid id, [FromBody] CreateFormPublicationHttpRequest request,
        CancellationToken cancellationToken)
    {
        var created = await publications.CreateAsync(new CreateFormPublicationRequest(id, request.ContentHash), cancellationToken);
        return created.IsSuccess
            ? AcceptedAtAction(nameof(GetPublication), new { id, publicationId = created.Value.PublicationId }, created.Value)
            : created.ToActionResult(this);
    }

    [HttpGet("{id:guid}/publications/{publicationId:guid}")]
    [HasPermission(Permissions.Forms.Read)]
    [ProducesResponseType<FormPublicationResponse>(200)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    [ProducesProblem(501)]
    public async Task<IActionResult> GetPublication([FromRoute] Guid id, [FromRoute] Guid publicationId,
        CancellationToken cancellationToken) =>
        (await publications.GetAsync(id, publicationId, cancellationToken)).ToActionResult(this);

    [HttpPost("{id:guid}/publications/{publicationId:guid}/check")]
    [HasPermission(Permissions.Forms.Publish)]
    [ProducesResponseType<FormPublicationResponse>(200)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(429)]
    [ProducesProblem(500)]
    [ProducesProblem(501)]
    public async Task<IActionResult> RefreshPublication([FromRoute] Guid id, [FromRoute] Guid publicationId,
        CancellationToken cancellationToken) =>
        (await publications.CheckPublicationAsync(id, publicationId, cancellationToken)).ToActionResult(this);

    [HttpPost("{id:guid}/publications/{publicationId:guid}/resolution")]
    [HasPermission(Permissions.Forms.Publish)]
    [ProducesResponseType<FormPublicationResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(500)]
    [ProducesProblem(501)]
    public async Task<IActionResult> ResolvePublication([FromRoute] Guid id, [FromRoute] Guid publicationId,
        [FromBody] ResolveFormPublicationHttpRequest request, CancellationToken cancellationToken) =>
        (await publications.ResolveAsync(new ResolveFormPublicationRequest(id, publicationId, request.Outcome), cancellationToken))
        .ToActionResult(this);

    [HttpPost("{id:guid}/publications/{publicationId:guid}/discard")]
    [HasPermission(Permissions.Forms.Publish)]
    [ProducesResponseType<FormPublicationResponse>(200)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(500)]
    [ProducesProblem(501)]
    public async Task<IActionResult> DiscardPublication([FromRoute] Guid id, [FromRoute] Guid publicationId,
        CancellationToken cancellationToken) =>
        (await publications.DiscardAsync(id, publicationId, cancellationToken)).ToActionResult(this);

    [HttpGet("{id:guid}/versions/{versionId:guid}/preview")]
    [NoStore]
    [HasPermission(Permissions.Forms.Read)]
    [ProducesResponseType<FormPreviewLinkResponse>(200)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(429)]
    [ProducesProblem(500)]
    [ProducesProblem(501)]
    [ProducesProblem(503)]
    public async Task<IActionResult> GetPreview([FromRoute] Guid id, [FromRoute] Guid versionId,
        CancellationToken cancellationToken) =>
        (await forms.GetPreviewAsync(id, versionId, cancellationToken)).ToActionResult(this);

    /// <summary>Lo que muestran los diálogos de dar de baja y de borrar, leído al abrirlos (E17).</summary>
    [HttpGet("{id:guid}/lifecycle")]
    [HasPermission(Permissions.Forms.Read)]
    [ProducesResponseType<FormLifecycleResponse>(200)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    [ProducesProblem(501)]
    public IActionResult GetLifecycle([FromRoute] Guid id) => Pending();

    /// <summary>Dar de baja (E17): sin cuerpo, sin version ni Idempotency-Key; lo protege el estado.</summary>
    [HttpPost("{id:guid}/deactivation")]
    [HasPermission(Permissions.Forms.Publish)]
    [ProducesResponseType<FormDeactivationResponse>(200)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(500)]
    [ProducesProblem(501)]
    public async Task<IActionResult> Deactivate([FromRoute] Guid id, CancellationToken cancellationToken) =>
        (await forms.DeactivateAsync(id, cancellationToken)).ToActionResult(this);

    /// <summary>Borrar (E17): con la version del formulario; sin respuestas, envíos abiertos ni publicación en curso.</summary>
    [HttpDelete("{id:guid}")]
    [HasPermission(Permissions.Forms.Manage)]
    [ProducesResponseType(204)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(500)]
    [ProducesProblem(501)]
    public async Task<IActionResult> Remove([FromRoute] Guid id, [FromQuery] uint? version, CancellationToken cancellationToken) =>
        (await forms.DeleteAsync(new DeleteFormRequest(id, version), cancellationToken)).ToActionResult(this);

    /// <summary>El nombre y el prefijo que se proponen para copiar el formulario (E17).</summary>
    [HttpGet("{id:guid}/copy-proposal")]
    [HasPermission(Permissions.Forms.Manage)]
    [ProducesResponseType<FormCopyProposalResponse>(200)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    [ProducesProblem(501)]
    public async Task<IActionResult> GetCopyProposal([FromRoute] Guid id, CancellationToken cancellationToken) =>
        (await forms.ProposeCopyAsync(id, cancellationToken)).ToActionResult(this);

    /// <summary>Copiar (E17): un formulario nuevo en borrador con el borrador idéntico al del original.</summary>
    [HttpPost("{id:guid}/copies")]
    [Idempotent]
    [HasPermission(Permissions.Forms.Manage)]
    [ProducesResponseType<FormDetailResponse>(201)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(422)]
    [ProducesProblem(500)]
    [ProducesProblem(501)]
    public async Task<IActionResult> Copy([FromRoute] Guid id, [FromBody] CopyFormHttpRequest request, CancellationToken cancellationToken) =>
        (await forms.CopyAsync(new CopyFormRequest(id, request.Name, request.Prefix), cancellationToken))
        .ToCreatedResult(this, nameof(Get), copied => new { id = copied.Id });

    private static IReadOnlyList<FormQuestionInput>? ToQuestions(IReadOnlyList<FormQuestionHttpInput>? questions) =>
        questions is null ? null : [.. questions.Select(question => question is null ? null! : new FormQuestionInput(
            question.FieldId,
            question.Type,
            question.Label,
            question.Help,
            question.Required,
            question.MaxLength,
            question.Decimals,
            question.MinSelections,
            question.MaxSelections,
            question.CatalogId,
            question.Presentation is null ? null : new FormCatalogPresentationDetail(question.Presentation.Title!, question.Presentation.Description!),
            question.Options is null ? null : [.. question.Options.Select(option => option is null ? null! : new FormChoiceInput(option.ChoiceId, option.Label))],
            FormRecipientFilterHttpInput.ToInputs(question.RecipientFilters)))];

    private static IReadOnlyList<FormSectionTitleInput>? ToTitles(IReadOnlyList<FormSectionTitleHttpInput>? titles) =>
        titles is null ? null : [.. titles.Select(title => title is null ? null! : new FormSectionTitleInput(title.TitleId, title.Text, title.Start))];

    private IActionResult Pending() => Result.Failure(ContractErrors.NotImplemented).ToActionResult(this);
}

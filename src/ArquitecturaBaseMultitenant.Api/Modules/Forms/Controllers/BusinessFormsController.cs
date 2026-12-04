using ArquitecturaBaseMultitenant.Api.Authorization;
using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.Hosting;
using ArquitecturaBaseMultitenant.Api.Idempotency;
using ArquitecturaBaseMultitenant.Api.Modules.Forms.Contracts;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Api.Tenancy;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.AspNetCore.Mvc;
using Microsoft.FeatureManagement.Mvc;

namespace ArquitecturaBaseMultitenant.Api.Modules.Forms.Controllers;

/// <summary>
/// Los formularios de la organización (E14): el listado, el alta y el borrador, comprobar y publicar en WhatsApp, consultar o
/// resolver una publicación y abrir la vista oficial. Contrato publicado en la K1: cada ruta responde 501 hasta que B3, B5 o B7 la
/// conecte con su servicio. Un formulario ajeno o con <c>forms</c> apagada responde 404, igual que uno inexistente.
/// </summary>
[ApiController]
[Route("api/organization/forms")]
[Tags("Forms")]
[Access(Access.Business)]
[FeatureGate("forms")]
public sealed class BusinessFormsController : ControllerBase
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
    public IActionResult List([FromQuery] FormListHttpQuery query) => Pending();

    [HttpGet("filter-counts")]
    [HasPermission(Permissions.Forms.Read)]
    [ProducesResponseType<FormFilterCountsResponse>(200)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    [ProducesProblem(501)]
    public IActionResult GetFilterCounts() => Pending();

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
    public IActionResult Create([FromBody] CreateFormHttpRequest request) => Pending();

    [HttpGet("{id:guid}")]
    [HasPermission(Permissions.Forms.Read)]
    [ProducesResponseType<FormDetailResponse>(200)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    [ProducesProblem(501)]
    public IActionResult Get([FromRoute] Guid id) => Pending();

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
    public IActionResult UpdateDraft([FromRoute] Guid id, [FromBody] UpdateFormDraftHttpRequest request) => Pending();

    [HttpPost("{id:guid}/publication-checks")]
    [HasPermission(Permissions.Forms.Publish)]
    [ProducesResponseType<PublicationCheckResponse>(200)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    [ProducesProblem(501)]
    public IActionResult CheckPublication([FromRoute] Guid id) => Pending();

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
    public IActionResult CreatePublication([FromRoute] Guid id, [FromBody] CreateFormPublicationHttpRequest request) => Pending();

    [HttpGet("{id:guid}/publications/{publicationId:guid}")]
    [HasPermission(Permissions.Forms.Read)]
    [ProducesResponseType<FormPublicationResponse>(200)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    [ProducesProblem(501)]
    public IActionResult GetPublication([FromRoute] Guid id, [FromRoute] Guid publicationId) => Pending();

    [HttpPost("{id:guid}/publications/{publicationId:guid}/check")]
    [HasPermission(Permissions.Forms.Publish)]
    [ProducesResponseType<FormPublicationResponse>(200)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(429)]
    [ProducesProblem(500)]
    [ProducesProblem(501)]
    public IActionResult RefreshPublication([FromRoute] Guid id, [FromRoute] Guid publicationId) => Pending();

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
    public IActionResult ResolvePublication([FromRoute] Guid id, [FromRoute] Guid publicationId,
        [FromBody] ResolveFormPublicationHttpRequest request) => Pending();

    [HttpPost("{id:guid}/publications/{publicationId:guid}/discard")]
    [HasPermission(Permissions.Forms.Publish)]
    [ProducesResponseType<FormPublicationResponse>(200)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(500)]
    [ProducesProblem(501)]
    public IActionResult DiscardPublication([FromRoute] Guid id, [FromRoute] Guid publicationId) => Pending();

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
    public IActionResult GetPreview([FromRoute] Guid id, [FromRoute] Guid versionId) => Pending();

    private IActionResult Pending() => Result.Failure(ContractErrors.NotImplemented).ToActionResult(this);
}

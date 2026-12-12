using ArquitecturaBaseMultitenant.Api.Authorization;
using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.Features;
using ArquitecturaBaseMultitenant.Api.Idempotency;
using ArquitecturaBaseMultitenant.Api.Modules.Forms.Contracts;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Api.Tenancy;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Models.Common;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.AspNetCore.Mvc;

namespace ArquitecturaBaseMultitenant.Api.Modules.Forms.Controllers;

/// <summary>Administración de plantillas y categorías globales.</summary>
[ApiController]
[Route("api/platform/forms")]
[Tags("Forms Platform management")]
[Access(Access.Platform)]
[InstalledModuleRoute(FormsApiModule.ManagementRoute, InstalledModuleRouteCategory.PlatformManagement)]
[HasPlatformPermission(PlatformPermissions.FormTemplates.Manage)]
public sealed class PlatformFormTemplatesController : ControllerBase
{
    [HttpGet("templates")]
    [ProducesResponseType<PagedResult<FormTemplateListItemResponse>>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    [ProducesProblem(501)]
    public IActionResult List([FromQuery] FormTemplateListHttpQuery query) => Result.Failure(ContractErrors.NotImplemented).ToActionResult(this);

    [HttpGet("templates/filter-counts")]
    [ProducesResponseType<FormTemplateFilterCountsResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    [ProducesProblem(501)]
    public IActionResult GetFilterCounts([FromQuery] FormTemplateFilterCountsHttpQuery query) => Result.Failure(ContractErrors.NotImplemented).ToActionResult(this);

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
    [ProducesProblem(501)]
    public IActionResult Create([FromBody] CreateFormTemplateHttpRequest request) => Result.Failure(ContractErrors.NotImplemented).ToActionResult(this);

    [HttpGet("templates/{id:guid}")]
    [ProducesResponseType<FormTemplateDetailResponse>(200)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    [ProducesProblem(501)]
    public IActionResult Get([FromRoute] Guid id) => Result.Failure(ContractErrors.NotImplemented).ToActionResult(this);

    [HttpGet("templates/{id:guid}/versions")]
    [ProducesResponseType<CursorResult<FormTemplateVersionResponse>>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    [ProducesProblem(501)]
    public IActionResult ListVersions([FromRoute] Guid id, [FromQuery] FormTemplateVersionsHttpQuery query) => Result.Failure(ContractErrors.NotImplemented).ToActionResult(this);

    [HttpPut("templates/{id:guid}/draft")]
    [ResponseVersion("Version")]
    [ProducesResponseType<VersionResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(500)]
    [ProducesProblem(501)]
    public IActionResult SaveDraft([FromRoute] Guid id, [FromBody] SaveFormTemplateDraftHttpRequest request) => Result.Failure(ContractErrors.NotImplemented).ToActionResult(this);

    [HttpPost("templates/{id:guid}/publication-checks")]
    [ProducesResponseType<FormTemplatePublicationCheckResponse>(200)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    [ProducesProblem(501)]
    public IActionResult CheckPublication([FromRoute] Guid id) => Result.Failure(ContractErrors.NotImplemented).ToActionResult(this);

    [HttpPost("templates/{id:guid}/publish")]
    [ResponseVersion("Version")]
    [ProducesResponseType<FormTemplatePublishResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(500)]
    [ProducesProblem(501)]
    public IActionResult Publish([FromRoute] Guid id, [FromBody] PublishFormTemplateHttpRequest request) => Result.Failure(ContractErrors.NotImplemented).ToActionResult(this);

    [HttpPost("templates/{id:guid}/retire")]
    [ResponseVersion("Version")]
    [ProducesResponseType<VersionResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(500)]
    [ProducesProblem(501)]
    public IActionResult Retire([FromRoute] Guid id, [FromBody] RetireFormTemplateHttpRequest request) => Result.Failure(ContractErrors.NotImplemented).ToActionResult(this);

    [HttpGet("template-categories")]
    [ProducesResponseType<PagedResult<PlatformFormTemplateCategoryResponse>>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    [ProducesProblem(501)]
    public IActionResult ListCategories([FromQuery] FormLibraryCategoryHttpQuery query) => Result.Failure(ContractErrors.NotImplemented).ToActionResult(this);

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
    [ProducesProblem(501)]
    public IActionResult CreateCategory([FromBody] CreateFormTemplateCategoryHttpRequest request) => Result.Failure(ContractErrors.NotImplemented).ToActionResult(this);

    [HttpPut("template-categories/{id:guid}")]
    [ResponseVersion("Version")]
    [ProducesResponseType<VersionResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(500)]
    [ProducesProblem(501)]
    public IActionResult UpdateCategory([FromRoute] Guid id, [FromBody] UpdateFormTemplateCategoryHttpRequest request) => Result.Failure(ContractErrors.NotImplemented).ToActionResult(this);

    [HttpPost("template-categories/{id:guid}/move")]
    [ResponseVersion("Version")]
    [ProducesResponseType<VersionResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(500)]
    [ProducesProblem(501)]
    public IActionResult MoveCategory([FromRoute] Guid id, [FromBody] MoveFormTemplateCategoryHttpRequest request) => Result.Failure(ContractErrors.NotImplemented).ToActionResult(this);

    [HttpDelete("template-categories/{id:guid}")]
    [ProducesResponseType(204)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(500)]
    [ProducesProblem(501)]
    public IActionResult DeleteCategory([FromRoute] Guid id, [FromBody] DeleteFormTemplateCategoryHttpRequest request) => Result.Failure(ContractErrors.NotImplemented).ToActionResult(this);
}

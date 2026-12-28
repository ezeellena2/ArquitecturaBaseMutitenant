using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Models;
using ArquitecturaBaseMultitenant.Api.Authorization;
using ArquitecturaBaseMultitenant.Api.Modules.Integrations.Contracts;
using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.Idempotency;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Api.Tenancy;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ListIntegrationFeedbackRequest = ArquitecturaBaseMultitenant.Application.Modules.Integrations.Models.ListIntegrationFeedbackRequest;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Integrations;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.AspNetCore.Mvc;
using Microsoft.FeatureManagement.Mvc;

namespace ArquitecturaBaseMultitenant.Api.Modules.Integrations.Controllers;

[ApiController]
[Route("api/organization/integrations")]
[Tags("Integraciones de la organización")]
[Access(Access.Business)]
[FeatureGate(IntegrationsFeature.Key)]
[HasPermission(Permissions.Integrations.Manage)]
public sealed class BusinessIntegrationsController(IIntegrationCredentialService service, IIntegrationFeedbackService feedback,
    IIntegrationToolsService tools) : ControllerBase
{
    [HttpGet("tools")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    [ProducesResponseType<IntegrationToolsResponse>(StatusCodes.Status200OK)]
    [ProducesProblem(StatusCodes.Status400BadRequest)]
    [ProducesProblem(StatusCodes.Status401Unauthorized)]
    [ProducesProblem(StatusCodes.Status403Forbidden)]
    [ProducesProblem(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Tools([FromQuery] Guid? credentialId, CancellationToken ct) =>
        (await tools.ListAsync(credentialId, ct)).ToActionResult(this);

    [HttpGet]
    [ProducesResponseType<PagedResult<IntegrationCredentialRowHttpResponse>>(StatusCodes.Status200OK)]
    [ProducesProblem(StatusCodes.Status400BadRequest)]
    [ProducesProblem(StatusCodes.Status401Unauthorized)]
    [ProducesProblem(StatusCodes.Status403Forbidden)]
    [ProducesProblem(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> List([FromQuery] IntegrationCredentialListHttpQuery query, CancellationToken ct) =>
        (await service.ListAsync(null, query.ToModel(), ct))
            .ToActionResult(this, value => value.Map(IntegrationCredentialHttpModels.ToContract));

    [HttpGet("{id:guid}")]
    [ProducesResponseType<IntegrationCredentialDetailHttpResponse>(StatusCodes.Status200OK)]
    [ProducesProblem(StatusCodes.Status401Unauthorized)]
    [ProducesProblem(StatusCodes.Status403Forbidden)]
    [ProducesProblem(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Get([FromRoute] Guid id, CancellationToken ct) =>
        (await service.GetAsync(id, ct)).ToActionResult(this, IntegrationCredentialHttpModels.ToContract);

    [HttpPost]
    [Idempotent(Mode = IdempotencyMode.DurableReference)]
    [IdempotencyDurable]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    [ProducesResponseType<IntegrationCredentialCreatedHttpResponse>(StatusCodes.Status201Created)]
    [ProducesProblem(StatusCodes.Status400BadRequest)]
    [ProducesProblem(StatusCodes.Status401Unauthorized)]
    [ProducesProblem(StatusCodes.Status403Forbidden)]
    [ProducesProblem(StatusCodes.Status404NotFound)]
    [ProducesProblem(StatusCodes.Status409Conflict)]
    [ProducesProblem(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> Create([FromBody] CreateIntegrationCredentialHttpRequest request, CancellationToken ct) =>
        IntegrationCredentialHttpModels.ToContract(await service.CreateAsync(null, null, request.ToModel(), ct))
            .ToCreatedResult(this, nameof(Get), value => new { value.Id });

    [HttpPut("{id:guid}")]
    [ResponseVersion("Version")]
    [ProducesResponseType<IntegrationCredentialDetailHttpResponse>(StatusCodes.Status200OK)]
    [ProducesProblem(StatusCodes.Status400BadRequest)]
    [ProducesProblem(StatusCodes.Status401Unauthorized)]
    [ProducesProblem(StatusCodes.Status403Forbidden)]
    [ProducesProblem(StatusCodes.Status404NotFound)]
    [ProducesProblem(StatusCodes.Status409Conflict)]
    [ProducesProblem(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> Update([FromRoute] Guid id, [FromBody] UpdateIntegrationCredentialHttpRequest request,
        CancellationToken ct) =>
        (await service.UpdateAsync(request.ToModel(id), ct)).ToActionResult(this, IntegrationCredentialHttpModels.ToContract);

    [HttpPost("{id:guid}/rotate")]
    [Idempotent(Mode = IdempotencyMode.DurableReference)]
    [IdempotencyDurable]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    [ResponseVersion("Version")]
    [ProducesResponseType<IntegrationCredentialCreatedHttpResponse>(StatusCodes.Status200OK)]
    [ProducesProblem(StatusCodes.Status400BadRequest)]
    [ProducesProblem(StatusCodes.Status401Unauthorized)]
    [ProducesProblem(StatusCodes.Status403Forbidden)]
    [ProducesProblem(StatusCodes.Status404NotFound)]
    [ProducesProblem(StatusCodes.Status409Conflict)]
    [ProducesProblem(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> Rotate([FromRoute] Guid id, [FromBody] RotateIntegrationCredentialHttpRequest request,
        CancellationToken ct) =>
        (await service.RotateAsync(null, null, new(id, request.ExpiresInDays, request.Version), ct))
            .ToActionResult(this, IntegrationCredentialHttpModels.ToContract);

    [HttpPost("{id:guid}/revoke")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesProblem(StatusCodes.Status400BadRequest)]
    [ProducesProblem(StatusCodes.Status401Unauthorized)]
    [ProducesProblem(StatusCodes.Status403Forbidden)]
    [ProducesProblem(StatusCodes.Status404NotFound)]
    [ProducesProblem(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Revoke([FromRoute] Guid id, [FromBody] RevokeIntegrationCredentialHttpRequest request,
        CancellationToken ct) =>
        (await service.RevokeAsync(null, null, new(id, request.Version), ct)).ToActionResult(this);

    [HttpGet("{id:guid}/feedback")]
    [ProducesResponseType<PagedResult<IntegrationFeedbackRowHttpResponse>>(StatusCodes.Status200OK)]
    [ProducesProblem(StatusCodes.Status400BadRequest)]
    [ProducesProblem(StatusCodes.Status401Unauthorized)]
    [ProducesProblem(StatusCodes.Status403Forbidden)]
    [ProducesProblem(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> ListFeedback([FromRoute] Guid id, [FromQuery] IntegrationFeedbackListHttpQuery query,
        CancellationToken ct) => (await feedback.ListAsync(id, new ListIntegrationFeedbackRequest
        {
            Page = query.Page ?? PagedRequest.DefaultPage,
            PageSize = query.PageSize ?? PagedRequest.DefaultPageSize,
        }, ct)).ToActionResult(this, value => value.Map(row => new IntegrationFeedbackRowHttpResponse(row.Id, row.Kind, row.Tool,
            row.Detail, row.TraceId, row.CreatedAtUtc)));

    [HttpGet("companies")]
    [ProducesResponseType<PagedResult<IntegrationCompanyOptionHttpResponse>>(StatusCodes.Status200OK)]
    [ProducesProblem(StatusCodes.Status400BadRequest)]
    [ProducesProblem(StatusCodes.Status401Unauthorized)]
    [ProducesProblem(StatusCodes.Status403Forbidden)]
    [ProducesProblem(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> ListCompanies([FromQuery] IntegrationCompanyListHttpQuery query, CancellationToken ct) =>
        (await service.ListCompaniesAsync(null, query.ToModel(), ct))
            .ToActionResult(this, value => value.Map(IntegrationCredentialHttpModels.ToContract));

    [HttpGet("roles")]
    [ProducesResponseType<PagedResult<IntegrationRoleOptionHttpResponse>>(StatusCodes.Status200OK)]
    [ProducesProblem(StatusCodes.Status400BadRequest)]
    [ProducesProblem(StatusCodes.Status401Unauthorized)]
    [ProducesProblem(StatusCodes.Status403Forbidden)]
    [ProducesProblem(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> ListRoles([FromQuery] IntegrationRoleListHttpQuery query, CancellationToken ct) =>
        (await service.ListRolesAsync(null, query.ToModel(), ct))
            .ToActionResult(this, value => value.Map(IntegrationCredentialHttpModels.ToContract));
}

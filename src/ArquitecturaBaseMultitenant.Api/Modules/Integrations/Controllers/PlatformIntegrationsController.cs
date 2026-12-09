using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Interfaces.Services;
using ArquitecturaBaseMultitenant.Api.Authorization;
using ArquitecturaBaseMultitenant.Api.Modules.Integrations.Contracts;
using ArquitecturaBaseMultitenant.Api.Features;
using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.Idempotency;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Api.Tenancy;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.AspNetCore.Mvc;

namespace ArquitecturaBaseMultitenant.Api.Modules.Integrations.Controllers;

[ApiController]
[Route("api/platform/tenants/{tenantId:guid}/integrations")]
[Tags("Integraciones de Plataforma")]
[Access(Access.Platform)]
[InstalledModuleRoute(IntegrationsApiModule.ManagementRoute, InstalledModuleRouteCategory.PlatformManagement)]
public sealed class PlatformIntegrationsController(IIntegrationCredentialService service) : ControllerBase
{
    [HttpGet]
    [HasPlatformPermission(PlatformPermissions.Integrations.Read)]
    [ProducesResponseType<PagedResult<IntegrationCredentialRowHttpResponse>>(StatusCodes.Status200OK)]
    [ProducesProblem(StatusCodes.Status400BadRequest)]
    [ProducesProblem(StatusCodes.Status401Unauthorized)]
    [ProducesProblem(StatusCodes.Status403Forbidden)]
    [ProducesProblem(StatusCodes.Status404NotFound)]
    [ProducesProblem(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> List([FromRoute] Guid tenantId, [FromQuery] PlatformIntegrationCredentialListHttpQuery query,
        CancellationToken ct) =>
        (await service.ListAsync(tenantId, query.ToModel(), ct))
            .ToActionResult(this, value => value.Map(IntegrationCredentialHttpModels.ToContract));

    [HttpPost]
    [HasPlatformPermission(PlatformPermissions.Integrations.Manage)]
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
    public async Task<IActionResult> Create([FromRoute] Guid tenantId, [FromBody] CreatePlatformIntegrationCredentialHttpRequest request,
        CancellationToken ct) =>
        IntegrationCredentialHttpModels.ToContract(await service.CreateAsync(tenantId, request.Reason, request.ToModel(), ct))
            .ToCreatedResult(this);

    [HttpPost("{id:guid}/rotate")]
    [HasPlatformPermission(PlatformPermissions.Integrations.Manage)]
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
    public async Task<IActionResult> Rotate([FromRoute] Guid tenantId, [FromRoute] Guid id,
        [FromBody] RotatePlatformIntegrationCredentialHttpRequest request, CancellationToken ct) =>
        (await service.RotateAsync(tenantId, request.Reason, new(id, request.ExpiresInDays, request.Version), ct))
            .ToActionResult(this, IntegrationCredentialHttpModels.ToContract);

    [HttpPost("{id:guid}/revoke")]
    [HasPlatformPermission(PlatformPermissions.Integrations.Manage)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesProblem(StatusCodes.Status400BadRequest)]
    [ProducesProblem(StatusCodes.Status401Unauthorized)]
    [ProducesProblem(StatusCodes.Status403Forbidden)]
    [ProducesProblem(StatusCodes.Status404NotFound)]
    [ProducesProblem(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Revoke([FromRoute] Guid tenantId, [FromRoute] Guid id,
        [FromBody] RevokePlatformIntegrationCredentialHttpRequest request, CancellationToken ct) =>
        (await service.RevokeAsync(tenantId, request.Reason, new(id, request.Version), ct)).ToActionResult(this);

    [HttpGet("companies")]
    [HasPlatformPermission(PlatformPermissions.Integrations.Manage)]
    [ProducesResponseType<PagedResult<IntegrationCompanyOptionHttpResponse>>(StatusCodes.Status200OK)]
    [ProducesProblem(StatusCodes.Status400BadRequest)]
    [ProducesProblem(StatusCodes.Status401Unauthorized)]
    [ProducesProblem(StatusCodes.Status403Forbidden)]
    [ProducesProblem(StatusCodes.Status404NotFound)]
    [ProducesProblem(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> ListCompanies([FromRoute] Guid tenantId, [FromQuery] IntegrationCompanyListHttpQuery query,
        CancellationToken ct) =>
        (await service.ListCompaniesAsync(tenantId, query.ToModel(), ct))
            .ToActionResult(this, value => value.Map(IntegrationCredentialHttpModels.ToContract));

    [HttpGet("roles")]
    [HasPlatformPermission(PlatformPermissions.Integrations.Manage)]
    [ProducesResponseType<PagedResult<IntegrationRoleOptionHttpResponse>>(StatusCodes.Status200OK)]
    [ProducesProblem(StatusCodes.Status400BadRequest)]
    [ProducesProblem(StatusCodes.Status401Unauthorized)]
    [ProducesProblem(StatusCodes.Status403Forbidden)]
    [ProducesProblem(StatusCodes.Status404NotFound)]
    [ProducesProblem(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> ListRoles([FromRoute] Guid tenantId, [FromQuery] IntegrationRoleListHttpQuery query,
        CancellationToken ct) =>
        (await service.ListRolesAsync(tenantId, query.ToModel(), ct))
            .ToActionResult(this, value => value.Map(IntegrationCredentialHttpModels.ToContract));
}

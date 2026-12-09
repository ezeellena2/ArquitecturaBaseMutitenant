using ArquitecturaBaseMultitenant.Api.Authorization;
using ArquitecturaBaseMultitenant.Api.Contracts.Integrations;
using ArquitecturaBaseMultitenant.Api.Contracts.Platform;
using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.Idempotency;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Api.Tenancy;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.AspNetCore.Mvc;

namespace ArquitecturaBaseMultitenant.Api.Controllers.Platform;

[ApiController]
[Route("api/platform/tenants/{tenantId:guid}/integrations")]
[Tags("Integraciones de Plataforma")]
[Access(Access.Platform)]
public sealed class PlatformIntegrationsController : ControllerBase
{
    [HttpGet]
    [HasPlatformPermission(PlatformPermissions.Integrations.Read)]
    [ProducesResponseType<PagedResult<IntegrationCredentialRow>>(StatusCodes.Status200OK)]
    [ProducesProblem(StatusCodes.Status400BadRequest)]
    [ProducesProblem(StatusCodes.Status401Unauthorized)]
    [ProducesProblem(StatusCodes.Status403Forbidden)]
    [ProducesProblem(StatusCodes.Status404NotFound)]
    [ProducesProblem(StatusCodes.Status409Conflict)]
    [ProducesProblem(StatusCodes.Status501NotImplemented)]
    public IActionResult List([FromRoute] Guid tenantId, [FromQuery] PlatformIntegrationCredentialListHttpQuery query) =>
        Result.Failure(ContractErrors.NotImplemented).ToActionResult(this);

    [HttpPost]
    [HasPlatformPermission(PlatformPermissions.Integrations.Manage)]
    [Idempotent(Mode = IdempotencyMode.DurableReference)]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    [ProducesResponseType<IntegrationCredentialCreated>(StatusCodes.Status201Created)]
    [ProducesProblem(StatusCodes.Status400BadRequest)]
    [ProducesProblem(StatusCodes.Status401Unauthorized)]
    [ProducesProblem(StatusCodes.Status403Forbidden)]
    [ProducesProblem(StatusCodes.Status404NotFound)]
    [ProducesProblem(StatusCodes.Status409Conflict)]
    [ProducesProblem(StatusCodes.Status422UnprocessableEntity)]
    [ProducesProblem(StatusCodes.Status501NotImplemented)]
    public IActionResult Create([FromRoute] Guid tenantId, [FromBody] CreatePlatformIntegrationCredentialHttpRequest request) =>
        Result.Failure(ContractErrors.NotImplemented).ToActionResult(this);

    [HttpPost("{id:guid}/rotate")]
    [HasPlatformPermission(PlatformPermissions.Integrations.Manage)]
    [Idempotent(Mode = IdempotencyMode.DurableReference)]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    [ProducesResponseType<IntegrationCredentialCreated>(StatusCodes.Status200OK)]
    [ProducesProblem(StatusCodes.Status400BadRequest)]
    [ProducesProblem(StatusCodes.Status401Unauthorized)]
    [ProducesProblem(StatusCodes.Status403Forbidden)]
    [ProducesProblem(StatusCodes.Status404NotFound)]
    [ProducesProblem(StatusCodes.Status409Conflict)]
    [ProducesProblem(StatusCodes.Status422UnprocessableEntity)]
    [ProducesProblem(StatusCodes.Status501NotImplemented)]
    public IActionResult Rotate([FromRoute] Guid tenantId, [FromRoute] Guid id,
        [FromBody] RotatePlatformIntegrationCredentialHttpRequest request) =>
        Result.Failure(ContractErrors.NotImplemented).ToActionResult(this);

    [HttpPost("{id:guid}/revoke")]
    [HasPlatformPermission(PlatformPermissions.Integrations.Manage)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesProblem(StatusCodes.Status400BadRequest)]
    [ProducesProblem(StatusCodes.Status401Unauthorized)]
    [ProducesProblem(StatusCodes.Status403Forbidden)]
    [ProducesProblem(StatusCodes.Status404NotFound)]
    [ProducesProblem(StatusCodes.Status409Conflict)]
    [ProducesProblem(StatusCodes.Status501NotImplemented)]
    public IActionResult Revoke([FromRoute] Guid tenantId, [FromRoute] Guid id,
        [FromBody] RevokePlatformIntegrationCredentialHttpRequest request) =>
        Result.Failure(ContractErrors.NotImplemented).ToActionResult(this);

    [HttpGet("companies")]
    [HasPlatformPermission(PlatformPermissions.Integrations.Manage)]
    [ProducesResponseType<PagedResult<IntegrationCompanyOption>>(StatusCodes.Status200OK)]
    [ProducesProblem(StatusCodes.Status400BadRequest)]
    [ProducesProblem(StatusCodes.Status401Unauthorized)]
    [ProducesProblem(StatusCodes.Status403Forbidden)]
    [ProducesProblem(StatusCodes.Status404NotFound)]
    [ProducesProblem(StatusCodes.Status409Conflict)]
    [ProducesProblem(StatusCodes.Status501NotImplemented)]
    public IActionResult ListCompanies([FromRoute] Guid tenantId, [FromQuery] IntegrationCompanyListHttpQuery query) =>
        Result.Failure(ContractErrors.NotImplemented).ToActionResult(this);

    [HttpGet("roles")]
    [HasPlatformPermission(PlatformPermissions.Integrations.Manage)]
    [ProducesResponseType<PagedResult<IntegrationRoleOption>>(StatusCodes.Status200OK)]
    [ProducesProblem(StatusCodes.Status400BadRequest)]
    [ProducesProblem(StatusCodes.Status401Unauthorized)]
    [ProducesProblem(StatusCodes.Status403Forbidden)]
    [ProducesProblem(StatusCodes.Status404NotFound)]
    [ProducesProblem(StatusCodes.Status409Conflict)]
    [ProducesProblem(StatusCodes.Status501NotImplemented)]
    public IActionResult ListRoles([FromRoute] Guid tenantId, [FromQuery] IntegrationRoleListHttpQuery query) =>
        Result.Failure(ContractErrors.NotImplemented).ToActionResult(this);
}

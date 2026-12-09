using ArquitecturaBaseMultitenant.Api.Authorization;
using ArquitecturaBaseMultitenant.Api.Contracts.Integrations;
using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.Idempotency;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Api.Tenancy;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Integrations;
using ArquitecturaBaseMultitenant.Domain.Results;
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
public sealed class BusinessIntegrationsController : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<PagedResult<IntegrationCredentialRow>>(StatusCodes.Status200OK)]
    [ProducesProblem(StatusCodes.Status400BadRequest)]
    [ProducesProblem(StatusCodes.Status401Unauthorized)]
    [ProducesProblem(StatusCodes.Status403Forbidden)]
    [ProducesProblem(StatusCodes.Status404NotFound)]
    [ProducesProblem(StatusCodes.Status501NotImplemented)]
    public IActionResult List([FromQuery] IntegrationCredentialListHttpQuery query) =>
        Result.Failure(ContractErrors.NotImplemented).ToActionResult(this);

    [HttpGet("{id:guid}")]
    [ProducesResponseType<IntegrationCredentialDetail>(StatusCodes.Status200OK)]
    [ProducesProblem(StatusCodes.Status401Unauthorized)]
    [ProducesProblem(StatusCodes.Status403Forbidden)]
    [ProducesProblem(StatusCodes.Status404NotFound)]
    [ProducesProblem(StatusCodes.Status501NotImplemented)]
    public IActionResult Get([FromRoute] Guid id) =>
        Result.Failure(ContractErrors.NotImplemented).ToActionResult(this);

    [HttpPost]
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
    public IActionResult Create([FromBody] CreateIntegrationCredentialHttpRequest request) =>
        Result.Failure(ContractErrors.NotImplemented).ToActionResult(this);

    [HttpPut("{id:guid}")]
    [ProducesResponseType<IntegrationCredentialDetail>(StatusCodes.Status200OK)]
    [ProducesProblem(StatusCodes.Status400BadRequest)]
    [ProducesProblem(StatusCodes.Status401Unauthorized)]
    [ProducesProblem(StatusCodes.Status403Forbidden)]
    [ProducesProblem(StatusCodes.Status404NotFound)]
    [ProducesProblem(StatusCodes.Status409Conflict)]
    [ProducesProblem(StatusCodes.Status422UnprocessableEntity)]
    [ProducesProblem(StatusCodes.Status501NotImplemented)]
    public IActionResult Update([FromRoute] Guid id, [FromBody] UpdateIntegrationCredentialHttpRequest request) =>
        Result.Failure(ContractErrors.NotImplemented).ToActionResult(this);

    [HttpPost("{id:guid}/rotate")]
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
    public IActionResult Rotate([FromRoute] Guid id, [FromBody] RotateIntegrationCredentialHttpRequest request) =>
        Result.Failure(ContractErrors.NotImplemented).ToActionResult(this);

    [HttpPost("{id:guid}/revoke")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesProblem(StatusCodes.Status400BadRequest)]
    [ProducesProblem(StatusCodes.Status401Unauthorized)]
    [ProducesProblem(StatusCodes.Status403Forbidden)]
    [ProducesProblem(StatusCodes.Status404NotFound)]
    [ProducesProblem(StatusCodes.Status409Conflict)]
    [ProducesProblem(StatusCodes.Status501NotImplemented)]
    public IActionResult Revoke([FromRoute] Guid id, [FromBody] RevokeIntegrationCredentialHttpRequest request) =>
        Result.Failure(ContractErrors.NotImplemented).ToActionResult(this);

    [HttpGet("{id:guid}/feedback")]
    [ProducesResponseType<PagedResult<IntegrationFeedbackRow>>(StatusCodes.Status200OK)]
    [ProducesProblem(StatusCodes.Status400BadRequest)]
    [ProducesProblem(StatusCodes.Status401Unauthorized)]
    [ProducesProblem(StatusCodes.Status403Forbidden)]
    [ProducesProblem(StatusCodes.Status404NotFound)]
    [ProducesProblem(StatusCodes.Status501NotImplemented)]
    public IActionResult ListFeedback([FromRoute] Guid id, [FromQuery] IntegrationFeedbackListHttpQuery query) =>
        Result.Failure(ContractErrors.NotImplemented).ToActionResult(this);

    [HttpGet("companies")]
    [ProducesResponseType<PagedResult<IntegrationCompanyOption>>(StatusCodes.Status200OK)]
    [ProducesProblem(StatusCodes.Status400BadRequest)]
    [ProducesProblem(StatusCodes.Status401Unauthorized)]
    [ProducesProblem(StatusCodes.Status403Forbidden)]
    [ProducesProblem(StatusCodes.Status404NotFound)]
    [ProducesProblem(StatusCodes.Status501NotImplemented)]
    public IActionResult ListCompanies([FromQuery] IntegrationCompanyListHttpQuery query) =>
        Result.Failure(ContractErrors.NotImplemented).ToActionResult(this);

    [HttpGet("roles")]
    [ProducesResponseType<PagedResult<IntegrationRoleOption>>(StatusCodes.Status200OK)]
    [ProducesProblem(StatusCodes.Status400BadRequest)]
    [ProducesProblem(StatusCodes.Status401Unauthorized)]
    [ProducesProblem(StatusCodes.Status403Forbidden)]
    [ProducesProblem(StatusCodes.Status404NotFound)]
    [ProducesProblem(StatusCodes.Status501NotImplemented)]
    public IActionResult ListRoles([FromQuery] IntegrationRoleListHttpQuery query) =>
        Result.Failure(ContractErrors.NotImplemented).ToActionResult(this);
}

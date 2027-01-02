using ArquitecturaBaseMultitenant.Api.Authorization;
using ArquitecturaBaseMultitenant.Api.Contracts.Organization;
using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.Idempotency;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Api.Tenancy;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Features;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.AspNetCore.Mvc;

namespace ArquitecturaBaseMultitenant.Api.Controllers.Organization;

/// <summary>Módulos y pedidos de la organización del acceso actual.</summary>
[ApiController]
[Route("api/organization/modules")]
[Tags("Módulos de la organización")]
[Access(Access.Business)]
public sealed class OrganizationModulesController(IOrganizationModuleService service) : ControllerBase
{
    [HttpGet]
    [HasPermission(Permissions.Modules.Read)]
    [ProducesResponseType<IReadOnlyList<OrganizationModuleResponse>>(StatusCodes.Status200OK)]
    [ProducesProblem(StatusCodes.Status401Unauthorized)]
    [ProducesProblem(StatusCodes.Status403Forbidden)]
    [ProducesProblem(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> List([FromQuery] string? key, CancellationToken ct) =>
        (await service.ListAsync(key, ct)).ToActionResult(this);

    [HttpPost("{key}/requests")]
    [HasPermission(Permissions.Modules.Manage)]
    [Idempotent]
    [ProducesResponseType<ModuleRequestedResponse>(StatusCodes.Status201Created)]
    [ProducesProblem(StatusCodes.Status400BadRequest)]
    [ProducesProblem(StatusCodes.Status401Unauthorized)]
    [ProducesProblem(StatusCodes.Status403Forbidden)]
    [ProducesProblem(StatusCodes.Status404NotFound)]
    [ProducesProblem(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> RequestModule(string key, [FromBody] RequestModuleHttpRequest request, CancellationToken ct)
    {
        var result = await service.RequestAsync(key, ct);
        return result.IsSuccess ? CreatedAtAction(nameof(List), new { key }, result.Value) : result.ToActionResult(this);
    }

    [HttpPost("{key}/trial")]
    [HasPermission(Permissions.Modules.Manage)]
    [Idempotent]
    [ProducesResponseType<ModuleTrialResponse>(StatusCodes.Status201Created)]
    [ProducesProblem(StatusCodes.Status400BadRequest)]
    [ProducesProblem(StatusCodes.Status401Unauthorized)]
    [ProducesProblem(StatusCodes.Status403Forbidden)]
    [ProducesProblem(StatusCodes.Status404NotFound)]
    [ProducesProblem(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> StartTrial(string key, [FromBody] StartModuleTrialHttpRequest request, CancellationToken ct)
    {
        var result = await service.StartTrialAsync(key, request.ToModel(), ct);
        return result.IsSuccess ? CreatedAtAction(nameof(List), new { key }, result.Value) : result.ToActionResult(this);
    }

    [HttpDelete("requests/{id:guid}")]
    [HasPermission(Permissions.Modules.Manage)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesProblem(StatusCodes.Status400BadRequest)]
    [ProducesProblem(StatusCodes.Status401Unauthorized)]
    [ProducesProblem(StatusCodes.Status403Forbidden)]
    [ProducesProblem(StatusCodes.Status404NotFound)]
    [ProducesProblem(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Cancel(Guid id, [FromQuery] uint? version, CancellationToken ct) =>
        (await service.CancelAsync(id, version, ct)).ToActionResult(this);
}

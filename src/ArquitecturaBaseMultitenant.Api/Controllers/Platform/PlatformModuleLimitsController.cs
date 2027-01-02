using ArquitecturaBaseMultitenant.Api.Authorization;
using ArquitecturaBaseMultitenant.Api.Contracts.Platform;
using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Api.Tenancy;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Common;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.AspNetCore.Mvc;

namespace ArquitecturaBaseMultitenant.Api.Controllers.Platform;

/// <summary>Los topes que rigen en una organización y las excepciones que le da Plataforma.</summary>
[ApiController]
[Route("api/platform/tenants/{id:guid}/limits")]
[Tags("Topes de una organización")]
[Access(Access.Platform)]
public sealed class PlatformModuleLimitsController(IModuleOverrideService service) : ControllerBase
{
    [HttpGet]
    [HasPlatformPermission(PlatformPermissions.Tenants.Read)]
    [ProducesResponseType<IReadOnlyList<PlatformLimitResponse>>(StatusCodes.Status200OK)]
    [ProducesProblem(StatusCodes.Status401Unauthorized)]
    [ProducesProblem(StatusCodes.Status403Forbidden)]
    [ProducesProblem(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> List(Guid id, CancellationToken ct) => (await service.ListAsync(id, ct)).ToActionResult(this);

    [HttpPut("{key}")]
    [HasPlatformPermission(PlatformPermissions.Tenants.Manage)]
    [ProducesResponseType<VersionResponse>(StatusCodes.Status200OK)]
    [ProducesProblem(StatusCodes.Status400BadRequest)]
    [ProducesProblem(StatusCodes.Status401Unauthorized)]
    [ProducesProblem(StatusCodes.Status403Forbidden)]
    [ProducesProblem(StatusCodes.Status404NotFound)]
    [ProducesProblem(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Set(Guid id, string key, [FromBody] SetModuleLimitHttpRequest request, CancellationToken ct) =>
        (await service.SetAsync(id, key, request.ToModel(), ct)).ToActionResult(this);

    [HttpDelete("{key}")]
    [HasPlatformPermission(PlatformPermissions.Tenants.Manage)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesProblem(StatusCodes.Status400BadRequest)]
    [ProducesProblem(StatusCodes.Status401Unauthorized)]
    [ProducesProblem(StatusCodes.Status403Forbidden)]
    [ProducesProblem(StatusCodes.Status404NotFound)]
    [ProducesProblem(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Remove(Guid id, string key, [FromBody] RemoveModuleLimitHttpRequest request, CancellationToken ct) =>
        (await service.RemoveAsync(id, key, request.Version, request.Reason, ct)).ToActionResult(this);
}

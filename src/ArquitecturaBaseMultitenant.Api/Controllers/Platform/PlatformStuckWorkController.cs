using ArquitecturaBaseMultitenant.Api.Authorization;
using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Api.Tenancy;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.AspNetCore.Mvc;

namespace ArquitecturaBaseMultitenant.Api.Controllers.Platform;

/// <summary>Publica las demoras por función y el diagnóstico de las colas de esta copia.</summary>
[ApiController]
[Route("api/platform/stuck-work")]
[Tags("Trabajos de Plataforma")]
[Access(Access.Platform)]
[HasPlatformPermission(PlatformPermissions.Jobs.Read)]
public sealed class PlatformStuckWorkController(IPlatformStuckWorkService service) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<StuckWorkResponse>(StatusCodes.Status200OK)]
    [ProducesProblem(StatusCodes.Status401Unauthorized)]
    [ProducesProblem(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> List(CancellationToken ct) =>
        (await service.ListAsync(ct)).ToActionResult(this);

    [HttpGet("technical")]
    [ProducesResponseType<TechnicalWorkResponse>(StatusCodes.Status200OK)]
    [ProducesProblem(StatusCodes.Status401Unauthorized)]
    [ProducesProblem(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> Technical(CancellationToken ct) =>
        (await service.TechnicalAsync(ct)).ToActionResult(this);
}

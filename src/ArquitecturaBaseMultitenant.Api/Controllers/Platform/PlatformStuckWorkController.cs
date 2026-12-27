using ArquitecturaBaseMultitenant.Api.Authorization;
using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Api.Tenancy;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.AspNetCore.Mvc;

namespace ArquitecturaBaseMultitenant.Api.Controllers.Platform;

/// <summary>Publica las demoras por función y el diagnóstico de las colas de esta copia.</summary>
[ApiController]
[Route("api/platform/stuck-work")]
[Tags("Trabajos de Plataforma")]
[Access(Access.Platform)]
[HasPlatformPermission(PlatformPermissions.Jobs.Read)]
public sealed class PlatformStuckWorkController : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<StuckWorkResponse>(StatusCodes.Status200OK)]
    [ProducesProblem(StatusCodes.Status401Unauthorized)]
    [ProducesProblem(StatusCodes.Status403Forbidden)]
    [ProducesProblem(StatusCodes.Status501NotImplemented)]
    public IActionResult List() =>
        Result.Failure(ContractErrors.NotImplemented).ToActionResult(this);

    [HttpGet("technical")]
    [ProducesResponseType<TechnicalWorkResponse>(StatusCodes.Status200OK)]
    [ProducesProblem(StatusCodes.Status401Unauthorized)]
    [ProducesProblem(StatusCodes.Status403Forbidden)]
    [ProducesProblem(StatusCodes.Status501NotImplemented)]
    public IActionResult Technical() =>
        Result.Failure(ContractErrors.NotImplemented).ToActionResult(this);
}

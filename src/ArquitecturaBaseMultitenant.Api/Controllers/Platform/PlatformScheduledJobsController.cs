using ArquitecturaBaseMultitenant.Api.Authorization;
using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Api.Tenancy;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.AspNetCore.Mvc;

namespace ArquitecturaBaseMultitenant.Api.Controllers.Platform;

/// <summary>Publica los horarios y el historial por cursor de los trabajos instalados.</summary>
[ApiController]
[Route("api/platform/scheduled-jobs")]
[Tags("Trabajos de Plataforma")]
[Access(Access.Platform)]
[HasPlatformPermission(PlatformPermissions.Jobs.Read)]
public sealed class PlatformScheduledJobsController : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<ScheduledJobsResponse>(StatusCodes.Status200OK)]
    [ProducesProblem(StatusCodes.Status401Unauthorized)]
    [ProducesProblem(StatusCodes.Status403Forbidden)]
    [ProducesProblem(StatusCodes.Status501NotImplemented)]
    public IActionResult List() =>
        Result.Failure(ContractErrors.NotImplemented).ToActionResult(this);

    [HttpGet("{id}")]
    [ProducesResponseType<ScheduledJobDetailResponse>(StatusCodes.Status200OK)]
    [ProducesProblem(StatusCodes.Status401Unauthorized)]
    [ProducesProblem(StatusCodes.Status403Forbidden)]
    [ProducesProblem(StatusCodes.Status404NotFound)]
    [ProducesProblem(StatusCodes.Status501NotImplemented)]
    public IActionResult Find([FromRoute] string id) =>
        Result.Failure(ContractErrors.NotImplemented).ToActionResult(this);

    [HttpGet("runs")]
    [ProducesResponseType<CursorResult<ScheduledJobRunResponse>>(StatusCodes.Status200OK)]
    [ProducesProblem(StatusCodes.Status400BadRequest)]
    [ProducesProblem(StatusCodes.Status401Unauthorized)]
    [ProducesProblem(StatusCodes.Status403Forbidden)]
    [ProducesProblem(StatusCodes.Status404NotFound)]
    [ProducesProblem(StatusCodes.Status501NotImplemented)]
    public IActionResult Runs([FromQuery] string? jobId, [FromQuery] long? number,
        [FromQuery] bool? attention, [FromQuery] string? cursor) =>
        Result.Failure(ContractErrors.NotImplemented).ToActionResult(this);
}

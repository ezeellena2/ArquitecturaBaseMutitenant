using ArquitecturaBaseMultitenant.Api.Authorization;
using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Api.Tenancy;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.AspNetCore.Mvc;

namespace ArquitecturaBaseMultitenant.Api.Controllers.Platform;

/// <summary>Publica los horarios y el historial por cursor de los trabajos instalados.</summary>
[ApiController]
[Route("api/platform/scheduled-jobs")]
[Tags("Trabajos de Plataforma")]
[Access(Access.Platform)]
[HasPlatformPermission(PlatformPermissions.Jobs.Read)]
public sealed class PlatformScheduledJobsController(IPlatformScheduledJobService service) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<ScheduledJobsResponse>(StatusCodes.Status200OK)]
    [ProducesProblem(StatusCodes.Status401Unauthorized)]
    [ProducesProblem(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> List(CancellationToken ct) =>
        (await service.ListAsync(ct)).ToActionResult(this);

    [HttpGet("{id}")]
    [ProducesResponseType<ScheduledJobDetailResponse>(StatusCodes.Status200OK)]
    [ProducesProblem(StatusCodes.Status401Unauthorized)]
    [ProducesProblem(StatusCodes.Status403Forbidden)]
    [ProducesProblem(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Find([FromRoute] string id, CancellationToken ct) =>
        (await service.FindAsync(id, ct)).ToActionResult(this);

    [HttpGet("runs")]
    [ProducesResponseType<CursorResult<ScheduledJobRunResponse>>(StatusCodes.Status200OK)]
    [ProducesProblem(StatusCodes.Status400BadRequest)]
    [ProducesProblem(StatusCodes.Status401Unauthorized)]
    [ProducesProblem(StatusCodes.Status403Forbidden)]
    [ProducesProblem(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Runs([FromQuery] string? jobId, [FromQuery] long? number,
        [FromQuery] bool? attention, [FromQuery] string? cursor, CancellationToken ct) =>
        (await service.RunsAsync(new ListScheduledJobRunsRequest(jobId, number, attention) { After = cursor }, ct)).ToActionResult(this);
}

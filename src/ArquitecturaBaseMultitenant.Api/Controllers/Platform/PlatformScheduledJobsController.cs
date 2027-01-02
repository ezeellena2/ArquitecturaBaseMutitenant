using ArquitecturaBaseMultitenant.Api.Authorization;
using ArquitecturaBaseMultitenant.Api.Contracts.Platform;
using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.Idempotency;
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
public sealed class PlatformScheduledJobsController(IPlatformScheduledJobService service, IPlatformJobScheduleService schedules)
    : ControllerBase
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

    /// <summary>Calcula los tres turnos siguientes de un horario sin guardarlo.</summary>
    [HttpGet("{id}/next-runs")]
    [ProducesResponseType<NextScheduledRunsResponse>(StatusCodes.Status200OK)]
    [ProducesProblem(StatusCodes.Status400BadRequest)]
    [ProducesProblem(StatusCodes.Status401Unauthorized)]
    [ProducesProblem(StatusCodes.Status403Forbidden)]
    [ProducesProblem(StatusCodes.Status404NotFound)]
    [ProducesProblem(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> Preview([FromRoute] string id, [FromQuery] SchedulePreviewQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        return (await schedules.PreviewAsync(id, query.ToModel(), ct)).ToActionResult(this);
    }

    [HttpPut("{id}")]
    [HasPlatformPermission(PlatformPermissions.Jobs.Manage)]
    [ProducesResponseType<ScheduledJobPolicyResponse>(StatusCodes.Status200OK)]
    [ProducesProblem(StatusCodes.Status400BadRequest)]
    [ProducesProblem(StatusCodes.Status401Unauthorized)]
    [ProducesProblem(StatusCodes.Status403Forbidden)]
    [ProducesProblem(StatusCodes.Status404NotFound)]
    [ProducesProblem(StatusCodes.Status409Conflict)]
    [ProducesProblem(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> Update([FromRoute] string id, [FromBody] UpdateScheduledJobHttpRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        return (await schedules.UpdateAsync(id, request.ToModel(), ct)).ToActionResult(this);
    }

    [HttpPost("{id}/runs")]
    [Idempotent]
    [HasPlatformPermission(PlatformPermissions.Jobs.Run)]
    [ProducesResponseType<ScheduledJobRunAcceptedResponse>(StatusCodes.Status202Accepted)]
    [ProducesProblem(StatusCodes.Status400BadRequest)]
    [ProducesProblem(StatusCodes.Status401Unauthorized)]
    [ProducesProblem(StatusCodes.Status403Forbidden)]
    [ProducesProblem(StatusCodes.Status404NotFound)]
    [ProducesProblem(StatusCodes.Status409Conflict)]
    [ProducesProblem(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> Run([FromRoute] string id, [FromBody] RunScheduledJobHttpRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var accepted = await schedules.RunAsync(id, request.ToModel(), ct);
        return accepted.IsSuccess ? Accepted(accepted.Value) : accepted.ToActionResult(this);
    }
}

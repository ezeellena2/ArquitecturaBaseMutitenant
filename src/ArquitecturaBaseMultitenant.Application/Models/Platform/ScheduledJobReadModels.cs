using System.Resources;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Domain.Platform;

namespace ArquitecturaBaseMultitenant.Application.Models.Platform;

/// <summary>Filtros opcionales de una página de diez corridas, en orden de la más reciente a la más antigua.</summary>
public sealed record ListScheduledJobRunsRequest(string? JobId, long? Number, bool? Attention) : CursorRequest;

public sealed record ScheduledJobDefinitionRow(string Id, string Cron, WorkFunction Function, ResourceManager Texts)
{
    /// <summary>Los modos que se pueden elegir desde el panel. Vacío, el trabajo está protegido.</summary>
    public IReadOnlyList<ScheduledJobMode> AllowedModes { get; init; } = [];
}

public sealed record ScheduledJobCalendarRow(string Id, string? Cron, string? TimeZoneId, DateTime? NextRunAtUtc,
    DateTime? LastExecutionAtUtc, DateTime? WaitingSinceUtc, bool Locked);

public sealed record ScheduledJobCounts(string Id, DateTime? LastCompletedAtUtc, int Failures, int Open, int Partial);

/// <summary>Criterio de atención traducible a SQL. Los estados y los plazos los decide WorkStatePolicy.</summary>
public sealed record JobAttentionFilter(JobRunOutcome[] Outcomes, JobRunReason[] SkipReasons,
    string[] LockedIds, DateTime RunningBeforeUtc);

/// <summary>Datos de una ejecución para el operador, sin el vínculo interno a Auditoría.</summary>
public sealed record ScheduledJobRunRow
{
    public required long Number { get; init; }
    public required string JobId { get; init; }
    public required JobRunOrigin Origin { get; init; }
    public required DateTime? StartedAtUtc { get; init; }
    public required DateTime? RequestedAtUtc { get; init; }
    public required DateTime? FinishedAtUtc { get; init; }
    public required JobRunOutcome Outcome { get; init; }
    public required JobRunReason? Reason { get; init; }
    public required int? FailedScopes { get; init; }
    public required long? Affected { get; init; }
    public required bool HasPendingWork { get; init; }
}

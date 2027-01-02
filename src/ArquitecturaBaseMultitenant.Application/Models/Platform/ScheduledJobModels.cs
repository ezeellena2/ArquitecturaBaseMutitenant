using System.Text.Json.Serialization;
using ArquitecturaBaseMultitenant.Domain.Platform;

namespace ArquitecturaBaseMultitenant.Application.Models.Platform;

/// <summary>Estado de una corrida, del horario que la espera o de una función con trabajo en cola.</summary>
public enum WorkState
{
    [JsonStringEnumMemberName("completed")] Completed,
    [JsonStringEnumMemberName("upToDate")] UpToDate,
    [JsonStringEnumMemberName("requested")] Requested,
    [JsonStringEnumMemberName("running")] Running,
    [JsonStringEnumMemberName("retrying")] Retrying,
    [JsonStringEnumMemberName("partial")] Partial,
    [JsonStringEnumMemberName("skipped")] Skipped,
    [JsonStringEnumMemberName("late")] Late,
    [JsonStringEnumMemberName("failed")] Failed,
    [JsonStringEnumMemberName("review")] Review,
    [JsonStringEnumMemberName("noData")] NoData,
}

/// <summary>Frecuencias que se pueden explicar sin publicar la expresión interna del calendario.</summary>
public enum JobScheduleKind
{
    [JsonStringEnumMemberName("interval")] Interval,
    [JsonStringEnumMemberName("hourly")] Hourly,
    [JsonStringEnumMemberName("daily")] Daily,
    [JsonStringEnumMemberName("custom")] Custom,
    [JsonStringEnumMemberName("weekly")] Weekly,
}

public sealed record JobScheduleResponse(JobScheduleKind Kind, int? IntervalMinutes, int? MinuteOfHour,
    TimeOnly? TimeOfDay, string TimeZoneId)
{
    public IReadOnlyList<int> Days { get; init; } = [];
}

public sealed record JobFunctionResponse(string Key, string Name);

/// <summary>Una ejecución sin datos de cuentas ni de organizaciones. El motivo se traduce antes de entregarlo.</summary>
public sealed record JobExecutionResponse(long Number, DateTime? StartedAtUtc, DateTime? FinishedAtUtc,
    WorkState Outcome, JobRunReason? Reason, string? ReasonText, int? FailedScopes, long? Affected,
    string? Unit, bool HasPendingWork, bool LimitReached, bool FailedScopesLimitReached)
{
    public string? ResultText { get; init; }
}

public sealed record ScheduledJobRunResponse(string JobId, string JobName, JobRunOrigin Origin,
    long Number, DateTime? StartedAtUtc, DateTime? FinishedAtUtc, WorkState Outcome, JobRunReason? Reason,
    string? ReasonText, int? FailedScopes, long? Affected, string? Unit, bool HasPendingWork, bool LimitReached, bool FailedScopesLimitReached)
{
    public string? ResultText { get; init; }
}

public sealed record ScheduledJobsResponse(DateTime ObservedAtUtc, int Attention, int? FirstPriority, IReadOnlyList<ScheduledJobResponse> Jobs);

public sealed record ScheduledJobResponse(string Id, string Name, string Purpose, JobFunctionResponse Function,
    JobScheduleResponse Schedule, WorkState State, bool NeedsAttention, string Meanwhile, string NextStep,
    JobExecutionResponse? LastRun, DateTime? LastExecutionAtUtc,
    DateTime? LastCompletedAtUtc, int FailuresLast30Days, DateTime? NextRunAtUtc, bool Editable, string? NotEditableReason)
{
    public int PartialLast30Days { get; init; }

    /// <summary>Solo en un trabajo que se puede cambiar.</summary>
    public ScheduledJobPolicyResponse? Policy { get; init; }
    public string? ReasonText { get; init; }
}

/// <summary>La ficha conserva los campos de la lista y solo enlaza la función si tiene cola.</summary>
public sealed record ScheduledJobDetailResponse(string Id, string Name, JobFunctionResponse Function,
    JobScheduleResponse Schedule, WorkState State, bool NeedsAttention, string Meanwhile, string NextStep,
    JobExecutionResponse? LastRun, DateTime? LastExecutionAtUtc,
    DateTime? LastCompletedAtUtc, int FailuresLast30Days, DateTime? NextRunAtUtc,
    bool Editable, string? NotEditableReason, string Purpose, WorkFunctionResponse? Work)
{
    public int PartialLast30Days { get; init; }

    /// <summary>Solo en un trabajo que se puede cambiar.</summary>
    public ScheduledJobPolicyResponse? Policy { get; init; }
    public string? ReasonText { get; init; }
}

using ArquitecturaBaseMultitenant.Domain.Platform;

namespace ArquitecturaBaseMultitenant.Application.Models.Platform;

/// <summary>Horario elegido por el operador. Los días van de lunes 1 a domingo 7 y solo cuando la frecuencia es semanal.</summary>
public sealed record JobScheduleInput(JobScheduleKind? Kind, IReadOnlyList<int>? Days, TimeOnly? TimeOfDay, string? TimeZoneId)
{
    internal ScheduledJobTimetable ToTimetable() => new(Kind == JobScheduleKind.Weekly ? Days! : [], TimeOfDay!.Value, TimeZoneId!);
}

public sealed record UpdateScheduledJobRequest(ScheduledJobMode? Mode, JobScheduleInput? Schedule, DateTime? PausedUntilUtc,
    int? Version, string? Reason);

public sealed record RunScheduledJobRequest(int? Version, string? Reason, bool? Confirmed);

/// <summary>Turnos de un horario sin guardar. No reserva ninguno.</summary>
public sealed record NextScheduledRunsResponse(IReadOnlyList<DateTime> NextRunsUtc);

/// <summary>El pedido quedó aceptado. El resultado se busca en el historial con este número.</summary>
public sealed record ScheduledJobRunAcceptedResponse(long Number);

/// <summary>Qué rige hoy y qué se puede elegir. La versión existe también con el horario de origen. Cada trabajo trae sus dos advertencias.</summary>
public sealed record ScheduledJobPolicyResponse(ScheduledJobMode Mode, JobScheduleResponse Schedule,
    IReadOnlyList<ScheduledJobMode> AllowedModes, DateTime? PausedUntilUtc, int Version, DateTime? NextRunAtUtc,
    string Warning, string RunWarning);

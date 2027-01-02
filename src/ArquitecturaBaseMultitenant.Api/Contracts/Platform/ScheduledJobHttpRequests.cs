using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Domain.Platform;

namespace ArquitecturaBaseMultitenant.Api.Contracts.Platform;

/// <summary>Un horario sin guardar, por la dirección: no lleva nada privado. Los días se repiten, uno por parámetro.</summary>
public sealed class SchedulePreviewQuery
{
    public JobScheduleKind? Kind { get; init; }
    public IReadOnlyList<int>? Days { get; init; }
    public TimeOnly? TimeOfDay { get; init; }
    public string? TimeZoneId { get; init; }

    public JobScheduleInput ToModel() => new(Kind, Days, TimeOfDay, TimeZoneId);
}

/// <summary>Días de lunes 1 a domingo 7, solo con la frecuencia semanal.</summary>
public sealed record JobScheduleHttpInput(JobScheduleKind? Kind, IReadOnlyList<int>? Days, TimeOnly? TimeOfDay, string? TimeZoneId)
{
    public JobScheduleInput ToModel() => new(Kind, Days, TimeOfDay, TimeZoneId);
}

/// <summary>El motivo lo escribe el operador y puede nombrar a alguien: nunca se registra en los logs.</summary>
public sealed record UpdateScheduledJobHttpRequest(ScheduledJobMode? Mode, JobScheduleHttpInput? Schedule, DateTime? PausedUntilUtc,
    int? Version, string? Reason)
{
    public UpdateScheduledJobRequest ToModel() => new(Mode, Schedule?.ToModel(), PausedUntilUtc, Version, Reason);
    public override string ToString() => nameof(UpdateScheduledJobHttpRequest);
}

/// <summary>La confirmación viaja aparte del motivo para que un envío incompleto no corra nada.</summary>
public sealed record RunScheduledJobHttpRequest(int? Version, string? Reason, bool? Confirmed)
{
    public RunScheduledJobRequest ToModel() => new(Version, Reason, Confirmed);
    public override string ToString() => nameof(RunScheduledJobHttpRequest);
}

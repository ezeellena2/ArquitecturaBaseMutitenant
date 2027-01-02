using System.Globalization;
using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Platform;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Domain.Platform;

namespace ArquitecturaBaseMultitenant.Application.Services.Platform;

/// <summary>Une el horario guardado con el del código para que la lista, el guardado y el despacho digan lo mismo.</summary>
internal static class ScheduledJobPolicyBuilder
{
    /// <summary>Un pedido a mano que no empezó en este plazo ya no corre.</summary>
    public static readonly TimeSpan RequestLifetime = TimeSpan.FromMinutes(10);

    /// <summary>El horario del código de un trabajo que se puede cambiar: siempre es diario y en UTC.</summary>
    public static ScheduledJobTimetable Default(ScheduledJobDefinitionRow job) =>
        Schedule(job.Cron, TimeZoneInfo.Utc.Id) is { Kind: JobScheduleKind.Daily, TimeOfDay: { } time }
            ? new([], time, TimeZoneInfo.Utc.Id)
            : throw Invariant.Broken($"Scheduled job '{job.Id}' can only be configurable with a daily cron.");

    /// <summary>El próximo turno según lo guardado. Con una pausa, el primero que corre al terminar.</summary>
    public static DateTime? NextRunUtc(IScheduledJobScheduler scheduler, ScheduledJobDefinitionRow job, ScheduledJobPolicy? policy, DateTime nowUtc) =>
        policy is { FollowsTimetable: false } ? null
            : scheduler.Next(policy?.Timetable ?? Default(job), policy?.ResumesAfterUtc > nowUtc ? policy.ResumesAfterUtc.Value : nowUtc, 1)
                .Select(date => (DateTime?)date).FirstOrDefault();

    public static ScheduledJobPolicyResponse Response(IScheduledJobScheduler scheduler, ScheduledJobDefinitionRow job,
        ScheduledJobPolicy? policy, DateTime nowUtc)
    {
        var timetable = policy?.Timetable ?? Default(job);
        var paused = policy?.IsPausedAt(nowUtc) == true;
        // Una pausa cumplida se publica como automática: es lo que pasa de verdad.
        var mode = policy is null || (policy.Mode == ScheduledJobMode.Paused && !paused) ? ScheduledJobMode.Automatic : policy.Mode;
        return new(mode, Schedule(timetable), job.AllowedModes, paused ? policy!.PausedUntilUtc : null,
            policy?.Revision ?? ScheduledJobPolicy.InitialRevision, NextRunUtc(scheduler, job, policy, nowUtc),
            ScheduledJobResultBuilder.Text(job, "Warning")!, ScheduledJobResultBuilder.Text(job, "RunWarning")!);
    }

    public static JobScheduleResponse Schedule(ScheduledJobTimetable timetable) =>
        new(timetable.Days.Count == 0 ? JobScheduleKind.Daily : JobScheduleKind.Weekly, null, null, timetable.TimeOfDay, timetable.TimeZoneId)
        {
            Days = timetable.Days,
        };

    public static JobScheduleResponse Schedule(string cron, string zone)
    {
        var fields = cron.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (fields is [var minutes, var hours, "*", "*", "*"])
        {
            if (hours == "*" && minutes.StartsWith("*/", StringComparison.Ordinal)
                && int.TryParse(minutes.AsSpan(2), NumberStyles.None, CultureInfo.InvariantCulture, out var interval)
                && interval is >= 1 and <= 59)
                return new(JobScheduleKind.Interval, interval, null, null, zone);
            if (int.TryParse(minutes, NumberStyles.None, CultureInfo.InvariantCulture, out var minute) && minute is >= 0 and <= 59)
            {
                if (hours == "*") return new(JobScheduleKind.Hourly, null, minute, null, zone);
                if (int.TryParse(hours, NumberStyles.None, CultureInfo.InvariantCulture, out var hour) && hour is >= 0 and <= 23)
                    return new(JobScheduleKind.Daily, null, null, new TimeOnly(hour, minute), zone);
            }
        }
        return new(JobScheduleKind.Custom, null, null, null, zone);
    }
}

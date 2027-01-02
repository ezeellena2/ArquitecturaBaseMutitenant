using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Platform;
using ArquitecturaBaseMultitenant.Domain.Platform;
using Cronos;
using Hangfire;

namespace ArquitecturaBaseMultitenant.Infrastructure.Scheduling;

/// <summary>
/// Traduce el horario guardado al calendario de Hangfire. Los turnos se calculan con Cronos, la misma librería que Hangfire trae adentro y no
/// expone: por eso lo que se muestra antes de guardar es lo que después corre.
/// </summary>
internal sealed class ScheduledJobScheduler(ScheduledJobCatalogSync schedules, IRecurringJobManager recurringJobs) : IScheduledJobScheduler
{
    // 31 de febrero: el trabajo sigue en el calendario, sin próxima vez, y se puede disparar a pedido.
    private const string NeverCron = "0 0 31 2 *";

    public IReadOnlyList<DateTime> Next(ScheduledJobTimetable timetable, DateTime afterUtc, int count)
    {
        ArgumentNullException.ThrowIfNull(timetable);
        var expression = CronExpression.Parse(Cron(timetable));
        var zone = TimeZoneInfo.FindSystemTimeZoneById(timetable.TimeZoneId);
        var turns = new List<DateTime>(count);
        DateTime? turn = afterUtc;
        while (turns.Count < count && (turn = expression.GetNextOccurrence(turn.Value, zone)) is { } next) turns.Add(next);
        return turns;
    }

    public Task ApplyAsync(CancellationToken ct) => schedules.SyncAsync(ct);

    public void Trigger(string jobId) => recurringJobs.Trigger(jobId);

    /// <summary>Una pausa conserva su horario: las vueltas de esos días quedan omitidas y al terminar sigue sola.</summary>
    internal static string Cron(ScheduledJobPolicy policy) => policy.FollowsTimetable ? Cron(policy.Timetable) : NeverCron;

    private static string Cron(ScheduledJobTimetable timetable) => FormattableString.Invariant(
        $"{timetable.TimeOfDay.Minute} {timetable.TimeOfDay.Hour} * * {(timetable.Days.Count == 0 ? "*" : string.Join(',', timetable.Days))}");
}

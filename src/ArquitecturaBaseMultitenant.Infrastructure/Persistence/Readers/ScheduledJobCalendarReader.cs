using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Infrastructure.Scheduling;
using Hangfire.Common;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Readers;

/// <summary>Lee los horarios y los bloqueos en la conexión de la petición, incluso bajo solo lectura del Asistente.</summary>
internal sealed class ScheduledJobCalendarReader(ApplicationDbContext context, ScheduledJobCatalog catalog,
    WorkFunctionCatalog functions) : IScheduledJobCalendarReader
{
    public IReadOnlyCollection<ScheduledJobDefinitionRow> Installed { get; } = [.. catalog.All.Select(job =>
        new ScheduledJobDefinitionRow(job.Id, job.Cron, functions.ForJob(job.Id), job.Texts) { AllowedModes = job.AllowedModes })];

    public async Task<IReadOnlyList<ScheduledJobCalendarRow>> ListAsync(string[] ids, CancellationToken ct)
    {
        // El advisory lock de una sola clave bigint se publica en dos mitades sin signo, con objsubid = 1.
        var keys = ids.Select(ScheduledJobLocks.LockKey).ToArray();
        var rows = await context.Database.SqlQuery<CalendarRow>($"""
            SELECT j.id AS "Id", h.cron AS "Cron", h.zone AS "Zone", h.next_time AS "NextTime",
                   h.last_time AS "LastTime",
                   CASE WHEN q.statename IN ('Enqueued', 'Scheduled', 'Awaiting') THEN q.createdat END AS "WaitingSinceUtc",
                   EXISTS (
                       SELECT 1 FROM pg_catalog.pg_locks l
                       WHERE l.locktype = 'advisory' AND l.granted AND l.objsubid = 1
                         AND l.database = (SELECT oid FROM pg_catalog.pg_database WHERE datname = current_database())
                         AND l.classid::bigint = ((hashtextextended(j.lock_key, 0) >> 32) & 4294967295)
                         AND l.objid::bigint = (hashtextextended(j.lock_key, 0) & 4294967295)
                   ) AS "Locked"
            FROM unnest({ids}::text[], {keys}::text[]) AS j(id, lock_key)
            CROSS JOIN LATERAL (
                SELECT max(value) FILTER (WHERE field = 'Cron') AS cron,
                       max(value) FILTER (WHERE field = 'TimeZoneId') AS zone,
                       max(value) FILTER (WHERE field = 'NextExecution') AS next_time,
                       max(value) FILTER (WHERE field = 'LastExecution') AS last_time,
                       max(value) FILTER (WHERE field = 'LastJobId') AS last_id
                FROM hangfire.hash
                WHERE key = 'recurring-job:' || j.id
            ) AS h
            LEFT JOIN hangfire.job q ON q.id = nullif(h.last_id, '')::bigint
            """).ToListAsync(ct);

        return [.. rows.Select(row => new ScheduledJobCalendarRow(row.Id, row.Cron, row.Zone,
            ReadUtc(row.NextTime), row.WaitingSinceUtc.HasValue ? null : ReadUtc(row.LastTime),
            row.WaitingSinceUtc, row.Locked))];
    }

    private static DateTime? ReadUtc(string? value) =>
        string.IsNullOrEmpty(value) ? null : JobHelper.DeserializeDateTime(value).ToUniversalTime();

    private sealed record CalendarRow(string Id, string? Cron, string? Zone, string? NextTime,
        string? LastTime, DateTime? WaitingSinceUtc, bool Locked);
}

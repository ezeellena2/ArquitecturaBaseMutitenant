using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Platform;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Repositories;

/// <summary>Reserva el número visible dentro de la unidad de trabajo. Los finales tardíos no pisan un cierre anterior.</summary>
internal sealed class ScheduledJobRunRepository(ApplicationDbContext context) : IScheduledJobRunRepository
{
    public Task<long> NextNumberAsync(CancellationToken ct)
    {
        context.RequireTransaction();
        return context.Database.SqlQuery<long>($"""
            SELECT nextval(pg_get_serial_sequence('platform."ScheduledJobRuns"', 'Number')) AS "Value"
            """).SingleAsync(ct);
    }

    public void Add(ScheduledJobRun run)
    {
        context.RequireTransaction();
        context.Set<ScheduledJobRun>().Add(run);
    }

    public Task<ScheduledJobRun?> GetOpenAsync(long number, CancellationToken ct)
    {
        context.RequireTransaction();
        return context.Set<ScheduledJobRun>().FromSql($"""
            SELECT * FROM platform."ScheduledJobRuns"
            WHERE "Number" = {number} AND "StartedAtUtc" IS NOT NULL AND "FinishedAtUtc" IS NULL
            FOR UPDATE
            """).SingleOrDefaultAsync(ct);
    }

    public Task InterruptOpenAsync(string jobId, DateTime nowUtc, CancellationToken ct)
    {
        context.RequireTransaction();
        return context.Database.ExecuteSqlAsync($"""
            UPDATE platform."ScheduledJobRuns"
            SET "FinishedAtUtc" = {nowUtc}, "Outcome" = 'Failed', "Reason" = 'Interrupted'
            WHERE "JobId" = {jobId} AND "StartedAtUtc" IS NOT NULL AND "FinishedAtUtc" IS NULL
            """, ct);
    }

    public Task DeleteExpiredAsync(DateTime beforeUtc, int batchSize, CancellationToken ct)
    {
        context.RequireTransaction();
        return context.Database.ExecuteSqlAsync($"""
            DELETE FROM platform."ScheduledJobRuns" WHERE "Number" IN (
                SELECT "Number" FROM platform."ScheduledJobRuns" WHERE "FinishedAtUtc" < {beforeUtc}
                ORDER BY "FinishedAtUtc", "Number" LIMIT {batchSize} FOR UPDATE SKIP LOCKED)
            """, ct);
    }

    public Task<ScheduledJobRun?> GetRequestedAsync(string jobId, CancellationToken ct)
    {
        context.RequireTransaction();
        return Requested(jobId).OrderByDescending(run => run.Number).FirstOrDefaultAsync(ct);
    }

    public Task<long?> FindRunningAsync(string jobId, CancellationToken ct) =>
        context.Set<ScheduledJobRun>().AsNoTracking()
            .Where(run => run.JobId == jobId && run.StartedAtUtc != null && run.FinishedAtUtc == null)
            .MaxAsync(run => (long?)run.Number, ct);

    public Task<DateTime?> FindLastStartAsync(string jobId, CancellationToken ct) =>
        context.Set<ScheduledJobRun>().AsNoTracking()
            .Where(run => run.JobId == jobId && run.FinishedAtUtc != null && run.Outcome != JobRunOutcome.Skipped
                && (run.Reason == null || run.Reason != JobRunReason.Interrupted))
            .MaxAsync(run => run.StartedAtUtc, ct);

    public Task<ScheduledJobRequester?> FindRequesterAsync(string jobId, CancellationToken ct) =>
        (from run in Requested(jobId).AsNoTracking()
         join requested in context.SecurityEvents.AsNoTracking() on run.SecurityEventId equals requested.Id
         orderby run.Number descending
         select new ScheduledJobRequester(requested.Id, requested.ActorId)).FirstOrDefaultAsync(ct);

    public Task<string?> FindRequestedJobAsync(long number, CancellationToken ct) =>
        context.Set<ScheduledJobRun>().AsNoTracking()
            .Where(run => run.Number == number && run.Outcome == JobRunOutcome.Requested)
            .Select(run => run.JobId).SingleOrDefaultAsync(ct);

    private IQueryable<ScheduledJobRun> Requested(string jobId) =>
        context.Set<ScheduledJobRun>().Where(run => run.JobId == jobId && run.StartedAtUtc == null && run.FinishedAtUtc == null);
}

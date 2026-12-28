using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Domain.Platform;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Readers;

/// <summary>Dos consultas para todos los horarios y paginado en la base para las corridas individuales.</summary>
internal sealed class ScheduledJobRunReader(ApplicationDbContext context) : IScheduledJobRunReader
{
    private IQueryable<ScheduledJobRun> Runs => context.Set<ScheduledJobRun>().AsNoTracking();

    private static IQueryable<ScheduledJobRunRow> Rows(IQueryable<ScheduledJobRun> runs) =>
        runs.Select(run => new ScheduledJobRunRow
        {
            Number = run.Number,
            JobId = run.JobId,
            Origin = run.Origin,
            StartedAtUtc = run.StartedAtUtc,
            RequestedAtUtc = run.RequestedAtUtc,
            FinishedAtUtc = run.FinishedAtUtc,
            Outcome = run.Outcome,
            Reason = run.Reason,
            FailedScopes = run.FailedScopes,
            Affected = run.Affected,
            HasPendingWork = run.HasPendingWork
        });

    public async Task<IReadOnlyList<ScheduledJobRunRow>> LatestAsync(string[] ids, CancellationToken ct) =>
        // Como máximo dos filas por horario: la última omisión y la última ejecución, aunque se hayan superpuesto varias.
        await Rows(context.Set<ScheduledJobRun>().FromSql($"""
            SELECT DISTINCT ON ("JobId", ("Outcome" = 'Skipped')) *
            FROM platform."ScheduledJobRuns"
            WHERE "JobId" = ANY({ids})
            ORDER BY "JobId", ("Outcome" = 'Skipped'), "Number" DESC
            """).AsNoTracking()).ToListAsync(ct);

    public async Task<IReadOnlyList<ScheduledJobCounts>> TotalsAsync(string[] ids, DateTime sinceUtc, CancellationToken ct) =>
        await Runs.Where(run => ids.Contains(run.JobId))
            .GroupBy(run => run.JobId)
            .Select(group => new ScheduledJobCounts(group.Key,
                group.Max(run => run.Outcome == JobRunOutcome.Completed ? run.FinishedAtUtc : null),
                group.Count(run => run.Outcome == JobRunOutcome.Failed && run.FinishedAtUtc >= sinceUtc),
                group.Count(run => run.Outcome == JobRunOutcome.Running && run.StartedAtUtc >= sinceUtc),
                group.Count(run => run.Outcome == JobRunOutcome.Partial && run.FinishedAtUtc >= sinceUtc)))
            .ToListAsync(ct);

    public Task<CursorResult<ScheduledJobRunRow>> ListAsync(string[] ids, ListScheduledJobRunsRequest request,
        JobAttentionFilter filter, CancellationToken ct)
    {
        var query = Runs.Where(run => ids.Contains(run.JobId));
        if (request.Number is { } number)
            query = query.Where(run => run.Number == number);
        if (request.Attention is { } attention)
            query = query.Where(run => (filter.Outcomes.Contains(run.Outcome)
                || (run.Outcome == JobRunOutcome.Skipped && run.Reason.HasValue && filter.SkipReasons.Contains(run.Reason.Value))
                || (run.Outcome == JobRunOutcome.Running && (!filter.LockedIds.Contains(run.JobId)
                    || run.StartedAtUtc < filter.RunningBeforeUtc))) == attention);
        return Rows(query).ToCursorResultAsync(request, run => run.StartedAtUtc ?? run.RequestedAtUtc!.Value, run => run.Number, ct);
    }
}

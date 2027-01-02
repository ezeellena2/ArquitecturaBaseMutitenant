using System.Globalization;
using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Platform;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Platform;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Services.Platform;

/// <summary>Combina el catálogo instalado con el calendario y las corridas. Las tres lecturas usan la misma política.</summary>
internal sealed class PlatformScheduledJobService(IScheduledJobCalendarReader calendar, IScheduledJobRunReader runs,
    IRequestValidator validator, TimeProvider clock, ILogger<PlatformScheduledJobService> logger,
    IWorkSummaryReader summary, IScheduledJobPolicyRepository policies, IScheduledJobScheduler scheduler, ICurrentUser currentUser, IUserRepository users, DisplayFormatter formatter) : IPlatformScheduledJobService
{
    public Task<Result<ScheduledJobsResponse>> ListAsync(CancellationToken ct) =>
        OperationLog.RunAsync<ScheduledJobsResponse>(logger, clock, "ListScheduledJobs", async () =>
            await ReadAsync(calendar.Installed, ct));

    public Task<Result<ScheduledJobDetailResponse>> FindAsync(string id, CancellationToken ct) =>
        OperationLog.RunAsync<ScheduledJobDetailResponse>(logger, clock, "FindScheduledJob", async () =>
        {
            var job = calendar.Installed.SingleOrDefault(item => item.Id == id);
            if (job is null) return ScheduledJobErrors.NotFound;
            var row = (await ReadAsync([job], ct)).Jobs.Single();
            var work = (await summary.ReadAsync(ct)).Functions
                .SingleOrDefault(function => function.Key == row.Function.Key);
            return new ScheduledJobDetailResponse(row.Id, row.Name, row.Function, row.Schedule, row.State, row.NeedsAttention,
                row.Meanwhile, row.NextStep, row.LastRun, row.LastExecutionAtUtc, row.LastCompletedAtUtc, row.FailuresLast30Days,
                row.NextRunAtUtc, row.Editable, row.NotEditableReason, row.Purpose, work)
            {
                PartialLast30Days = row.PartialLast30Days,
                ReasonText = row.ReasonText,
                Policy = row.Policy,
            };
        });

    public Task<Result<CursorResult<ScheduledJobRunResponse>>> RunsAsync(ListScheduledJobRunsRequest request, CancellationToken ct) =>
        OperationLog.RunAsync<CursorResult<ScheduledJobRunResponse>>(logger, clock, "ListScheduledJobRuns", async () =>
        {
            ArgumentNullException.ThrowIfNull(request);
            if (await validator.ValidateAsync(request, ct) is { } invalid) return invalid;
            var jobs = calendar.Installed.Where(job => request.JobId is null || request.JobId == job.Id)
                .ToDictionary(job => job.Id, StringComparer.Ordinal);
            if (request.JobId is not null && jobs.Count == 0) return ScheduledJobErrors.NotFound;
            var ids = jobs.Keys.ToArray();
            var times = await calendar.ListAsync(ids, ct);
            var filter = WorkStatePolicy.History(times, clock.GetUtcNow().UtcDateTime);
            var page = await runs.ListAsync(ids, request, filter, ct);
            var results = new ScheduledJobResultBuilder(formatter, await formatter.CreateForCurrentCultureAsync(TimeZoneInfo.Utc.Id, ct));
            var items = page.Items.Select(run =>
            {
                var job = jobs[run.JobId];
                var row = results.Execution(job, run, filter.LockedIds.Contains(run.JobId, StringComparer.Ordinal));
                return new ScheduledJobRunResponse(job.Id, Text(job, "Name"), run.Origin, row.Number, row.StartedAtUtc,
                    row.FinishedAtUtc, row.Outcome, row.Reason, row.ReasonText, row.FailedScopes, row.Affected, row.Unit,
                    row.HasPendingWork, row.LimitReached, row.FailedScopesLimitReached)
                { ResultText = row.ResultText };
            });
            return new CursorResult<ScheduledJobRunResponse>([.. items], page.NextCursor, page.HasMore);
        });

    private async Task<ScheduledJobsResponse> ReadAsync(IReadOnlyCollection<ScheduledJobDefinitionRow> jobs, CancellationToken ct)
    {
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var ids = jobs.Select(job => job.Id).ToArray();
        var latest = (await runs.LatestAsync(ids, ct)).ToLookup(run => run.JobId, StringComparer.Ordinal);
        var totals = (await runs.TotalsAsync(ids, nowUtc.AddDays(-30), ct)).ToDictionary(row => row.Id, StringComparer.Ordinal);
        var times = (await calendar.ListAsync(ids, ct)).ToDictionary(row => row.Id, StringComparer.Ordinal);
        var saved = (await policies.ListAsync(ct)).ToDictionary(row => row.JobId, StringComparer.Ordinal);
        var results = await ResultsAsync(times.Values, nowUtc, ct);

        var rows = jobs.Select(job => Row(job, times[job.Id], saved.GetValueOrDefault(job.Id), [.. latest[job.Id]],
            totals.GetValueOrDefault(job.Id), results, nowUtc))
            .OrderBy(item => item.Priority ?? int.MaxValue)
            .ThenBy(item => item.Row.Name, StringComparer.CurrentCulture)
            .ThenBy(item => item.Row.Id, StringComparer.Ordinal).ToArray();
        return new ScheduledJobsResponse(nowUtc, rows.Count(item => item.Row.NeedsAttention),
            rows.FirstOrDefault().Priority, [.. rows.Select(item => item.Row)]);
    }

    private (ScheduledJobResponse Row, int? Priority) Row(ScheduledJobDefinitionRow job, ScheduledJobCalendarRow time, ScheduledJobPolicy? policy,
        ScheduledJobRunRow[] latest, ScheduledJobCounts? stats, ScheduledJobResultBuilder results, DateTime nowUtc)
    {
        var last = WorkStatePolicy.VisibleRun(latest);
        // Hangfire solo aporta una fecha. Si otra versión corrió después, no le atribuimos un resultado anterior.
        var observed = latest.Max(run => run.StartedAtUtc ?? run.RequestedAtUtc ?? run.FinishedAtUtc);
        var unrecorded = time.LastExecutionAtUtc.HasValue && (observed is null || time.LastExecutionAtUtc > observed);
        var execution = last is null || unrecorded ? null : results.Execution(job, last, time.Locked);
        var controls = job.AllowedModes.Count == 0 ? null : ScheduledJobPolicyBuilder.Response(scheduler, job, policy, nowUtc);
        // A pedido o desactivado, no tener próxima vez es lo esperado.
        var unscheduled = policy is { FollowsTimetable: false };
        var state = State(time, last, execution, unscheduled, nowUtc);
        var priority = WorkStatePolicy.Priority(state, execution?.StartedAtUtc, nowUtc, reason: execution?.Reason);
        var function = job.Function;
        var failures = (stats?.Failures ?? 0) + (time.Locked ? 0 : stats?.Open ?? 0);
        var row = new ScheduledJobResponse(job.Id, Text(job, "Name"), Text(job, "Purpose"),
            new JobFunctionResponse(function.Key, function.Texts.GetString($"WorkFunction.{function.Key}.Name", CultureInfo.CurrentUICulture)!),
            controls?.Schedule ?? Declared(job, time), state, priority.HasValue,
            Text(job, "Meanwhile"), NextStep(state, priority.HasValue, time.NextRunAtUtc is null && !unscheduled), execution,
            unrecorded ? time.LastExecutionAtUtc : execution?.StartedAtUtc, stats?.LastCompletedAtUtc,
            failures, policy is null ? time.NextRunAtUtc : controls!.NextRunAtUtc, controls is not null,
            controls is null ? Text(job, "NotEditableReason") : null)
        {
            PartialLast30Days = stats?.Partial ?? 0,
            ReasonText = results.ScheduleReason(time, nowUtc, unscheduled),
            Policy = controls,
        };
        return (Row: row, Priority: priority);
    }

    private static WorkState State(ScheduledJobCalendarRow time, ScheduledJobRunRow? last, JobExecutionResponse? execution, bool unscheduled,
        DateTime nowUtc) =>
        WorkStatePolicy.IsLate(time, nowUtc, unscheduled) || WorkStatePolicy.IsForgotten(last, nowUtc) ? WorkState.Late
            : execution?.Outcome ?? WorkState.NoData;

    private static JobScheduleResponse Declared(ScheduledJobDefinitionRow job, ScheduledJobCalendarRow time) =>
        ScheduledJobPolicyBuilder.Schedule(time.Cron ?? job.Cron, time.TimeZoneId ?? TimeZoneInfo.Utc.Id);

    private async Task<ScheduledJobResultBuilder> ResultsAsync(IEnumerable<ScheduledJobCalendarRow> times, DateTime nowUtc,
        CancellationToken ct)
    {
        // Solo hace falta consultar la zona de la cuenta si hay una hora de inicio que explicar.
        var zone = currentUser.UserId is { } id && times.Any(time => WorkStatePolicy.MissedStartUtc(time, nowUtc).HasValue)
            ? (await users.GetByIdAsync(id, ct))?.TimeZoneId : null;
        return new(formatter, await formatter.CreateForCurrentCultureAsync(zone ?? TimeZoneInfo.Utc.Id, ct));
    }

    private static string Text(ScheduledJobDefinitionRow job, string field) =>
        ScheduledJobResultBuilder.Text(job, field)!;

    private static string NextStep(WorkState state, bool attention, bool missingSchedule) =>
        WorkTexts.ResourceManager.GetString(state switch
        {
            WorkState.Partial => "Jobs.NextStep.Partial",
            WorkState.Late when missingSchedule => "Jobs.NextStep.NotScheduled",
            WorkState.Late => "Jobs.NextStep.Late",
            WorkState.NoData => "Jobs.NextStep.NoData",
            WorkState.Skipped when attention => "Jobs.NextStep.Keys",
            _ when attention => "Jobs.NextStep.Review",
            _ => "Jobs.NextStep.None"
        }, CultureInfo.CurrentUICulture)!;
}

using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Platform;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Platform;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Services.Platform;

/// <summary>
/// Guarda el horario, o el pedido de una corrida, junto con su evento y con el mensaje que lo aplica: si la copia se cae después del commit,
/// otra lo termina.
/// </summary>
internal sealed class PlatformJobScheduleService(IScheduledJobCalendarReader calendar, IScheduledJobPolicyRepository policies,
    IScheduledJobRunRepository runs, IScheduledJobScheduler scheduler, PlatformWorkAuditWriter audit, IMessageQueue queue,
    IRequestValidator validator, IUnitOfWork unitOfWork, TimeProvider clock, ILogger<PlatformJobScheduleService> logger)
    : IPlatformJobScheduleService
{
    private const int PreviewedRuns = 3;

    public Task<Result<NextScheduledRunsResponse>> PreviewAsync(string id, JobScheduleInput schedule, CancellationToken ct) =>
        OperationLog.RunAsync<NextScheduledRunsResponse>(logger, clock, "PreviewScheduledJob", async () =>
        {
            ArgumentNullException.ThrowIfNull(schedule);
            var job = Find(id);
            if (job.IsFailure) return job.Error;
            if (await validator.ValidateAsync(schedule, ct) is { } invalid) return invalid;
            return new NextScheduledRunsResponse(scheduler.Next(schedule.ToTimetable(), clock.GetUtcNow().UtcDateTime, PreviewedRuns));
        });

    public Task<Result<ScheduledJobPolicyResponse>> UpdateAsync(string id, UpdateScheduledJobRequest request, CancellationToken ct) =>
        OperationLog.RunAsync<ScheduledJobPolicyResponse>(logger, clock, "UpdateScheduledJob", async () =>
        {
            ArgumentNullException.ThrowIfNull(request);
            var job = Find(id);
            if (job.IsFailure) return job.Error;
            if (await validator.ValidateAsync(request, ct) is { } invalid) return invalid;
            var mode = request.Mode!.Value;
            if (!job.Value.AllowedModes.Contains(mode)) return FieldErrors.Validation("mode", ValidationTexts.FilterInvalid);
            if ((mode == ScheduledJobMode.Paused) != request.PausedUntilUtc.HasValue)
                return FieldErrors.Validation("pausedUntilUtc", ValidationTexts.JobPauseInvalid);

            var saved = await unitOfWork.ExecuteInTransactionAsync<Result<ScheduledJobPolicy>>(async token =>
            {
                await policies.LockAsync(id, token);
                var nowUtc = clock.GetUtcNow().UtcDateTime;
                var current = await policies.GetAsync(id, token);
                var policy = current ?? ScheduledJobPolicy.For(id);
                if (policy.Revision != request.Version) return RequestErrors.ConcurrencyConflict;
                if (request.PausedUntilUtc is { } until && !policy.CanPauseUntil(until, nowUtc))
                    return FieldErrors.Validation("pausedUntilUtc", ValidationTexts.JobPauseInvalid);
                var before = current?.Timetable ?? ScheduledJobPolicyBuilder.Default(job.Value);
                var (beforeMode, beforePause) = (policy.Mode, policy.PausedUntilUtc);
                policy.Change(mode, request.Schedule!.ToTimetable(), request.PausedUntilUtc, nowUtc);
                if (current is null) policies.Add(policy);
                audit.RecordSchedule(id, request.Reason!, policy, beforeMode, before, beforePause);
                await queue.SendAsync(new ApplyScheduledJobs(), token);
                return policy;
            }, CommitPolicy.OnSuccess, ct);
            return saved.IsFailure ? saved.Error
                : ScheduledJobPolicyBuilder.Response(scheduler, job.Value, saved.Value, clock.GetUtcNow().UtcDateTime);
        });

    public Task<Result<ScheduledJobRunAcceptedResponse>> RunAsync(string id, RunScheduledJobRequest request, CancellationToken ct) =>
        OperationLog.RunAsync<ScheduledJobRunAcceptedResponse>(logger, clock, "RequestScheduledJobRun", async () =>
        {
            ArgumentNullException.ThrowIfNull(request);
            var job = Find(id);
            if (job.IsFailure) return job.Error;
            if (await validator.ValidateAsync(request, ct) is { } invalid) return invalid;
            return await unitOfWork.ExecuteInTransactionAsync<Result<ScheduledJobRunAcceptedResponse>>(async token =>
            {
                await policies.LockAsync(id, token);
                var nowUtc = clock.GetUtcNow().UtcDateTime;
                var policy = await policies.GetAsync(id, token);
                if ((policy?.Revision ?? ScheduledJobPolicy.InitialRevision) != request.Version) return RequestErrors.ConcurrencyConflict;
                if (policy?.IsStoppedAt(nowUtc) == true) return ScheduledJobErrors.TurnedOff;

                // El evento queda también cuando el pedido se une a una corrida que ya existe.
                var changes = new SecurityEventChanges();
                changes.AddBoolean("jobs." + id + ".run", false, true);
                var requested = audit.Record(SecurityEventType.ScheduledJobRunRequested, request.Reason!, changes);
                if (await runs.FindRunningAsync(id, token) is { } running && (await calendar.ListAsync([id], token)).Single().Locked)
                    return new ScheduledJobRunAcceptedResponse(running);

                var pending = await runs.GetRequestedAsync(id, token);
                if (pending?.RequestedAtUtc < nowUtc - ScheduledJobPolicyBuilder.RequestLifetime)
                {
                    pending.Discard(JobRunReason.RequestExpired, nowUtc);
                    pending = null;
                }
                if (pending is null)
                {
                    pending = ScheduledJobRun.Request(await runs.NextNumberAsync(token), id, requested.Id, nowUtc);
                    runs.Add(pending);
                }
                else pending.Renew(requested.Id, nowUtc);
                await queue.SendAsync(new ApplyScheduledJobs(pending.Number), token);
                return new ScheduledJobRunAcceptedResponse(pending.Number);
            }, CommitPolicy.OnSuccess, ct);
        });

    public Task<Result> ConsumeAsync(ApplyScheduledJobs message, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "ApplyScheduledJobs", async () =>
        {
            ArgumentNullException.ThrowIfNull(message);
            await scheduler.ApplyAsync(ct);
            // Si ya empezó o se descartó, el mensaje repetido no dispara otra vuelta.
            if (message.RunNumber is { } number && await runs.FindRequestedJobAsync(number, ct) is { } jobId) scheduler.Trigger(jobId);
            return Result.Success();
        });

    private Result<ScheduledJobDefinitionRow> Find(string id)
    {
        var job = calendar.Installed.SingleOrDefault(item => item.Id == id);
        if (job is null) return ScheduledJobErrors.NotFound;
        return job.AllowedModes.Count == 0 ? ScheduledJobErrors.NotConfigurable : job;
    }
}

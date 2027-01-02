using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Platform;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Platform;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Services.Platform;

/// <summary>
/// Anota la ejecución que obtuvo el bloqueo y purga una tanda por final. El filtro registra las superposiciones. Un trabajo que se puede
/// cambiar corre solo con un pedido vigente o con un turno pendiente del horario guardado: lo que dispare otra versión queda omitido.
/// </summary>
internal sealed class ScheduledJobRunService(IScheduledJobRunRepository runs, IScheduledJobPolicyRepository policies,
    IScheduledJobCalendarReader calendar, IScheduledJobScheduler scheduler, IPlatformPermissionService permissions, IUnitOfWork unitOfWork,
    TimeProvider clock, ILogger<ScheduledJobRunService> logger) : IScheduledJobRunService
{
    private const int RetentionDays = 90;
    private const int BatchSize = 500;

    public Task<Result<ScheduledJobStart>> StartAsync(string jobId, CancellationToken ct) =>
        OperationLog.RunAsync<ScheduledJobStart>(logger, clock, "StartScheduledJobRun", async () =>
        {
            var job = calendar.Installed.SingleOrDefault(item => item.Id == jobId && item.AllowedModes.Count > 0);
            // El permiso de quien lo pidió se mira antes de abrir la transacción. Adentro se confirma que sea el mismo pedido.
            var requester = job is null ? null : await runs.FindRequesterAsync(jobId, ct);
            var allowed = requester is not null && await permissions.HasPermissionAsync(requester.OperatorId, PlatformPermissions.Jobs.Run, ct);
            return await unitOfWork.ExecuteInTransactionAsync<Result<ScheduledJobStart>>(async token =>
            {
                var nowUtc = clock.GetUtcNow().UtcDateTime;
                if (job is null)
                {
                    await runs.InterruptOpenAsync(jobId, nowUtc, token);
                    return await BeginAsync(jobId, nowUtc, token);
                }

                await policies.LockAsync(jobId, token);
                await runs.InterruptOpenAsync(jobId, nowUtc, token);
                var policy = await policies.GetAsync(jobId, token);
                ScheduledJobStart? discarded = null;
                if (requester is not null && await runs.GetRequestedAsync(jobId, token) is { } request
                    && request.SecurityEventId == requester.SecurityEventId)
                {
                    if (Objection(policy, request, allowed, nowUtc) is not { } reason)
                    {
                        request.Begin(nowUtc);
                        return new ScheduledJobStart(request.Number, null);
                    }
                    request.Discard(reason, nowUtc);
                    discarded = new(request.Number, reason);
                }

                if (await IsDueAsync(job, policy, nowUtc, token)) return await BeginAsync(jobId, nowUtc, token);
                if (discarded is not null) return discarded;
                var skipped = Stopped(policy, nowUtc) ?? JobRunReason.NotDue;
                var number = await runs.NextNumberAsync(token);
                runs.Add(ScheduledJobRun.Skip(number, jobId, skipped, nowUtc));
                return new ScheduledJobStart(number, skipped);
            }, CommitPolicy.OnSuccess, ct);
        });

    public Task<Result> FinishAsync(long number, ScheduledJobResult result, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "FinishScheduledJobRun", () =>
            unitOfWork.ExecuteInTransactionAsync(async token =>
            {
                var run = await runs.GetOpenAsync(number, token);
                if (run is null) return Result.Success();
                var nowUtc = clock.GetUtcNow().UtcDateTime;
                run.Finish(result, nowUtc);
                await runs.DeleteExpiredAsync(nowUtc.AddDays(-RetentionDays), BatchSize, token);
                return Result.Success();
            }, CommitPolicy.OnSuccess, ct));

    public Task<Result<bool>> CanRunUnrecordedAsync(string jobId, CancellationToken ct) =>
        OperationLog.RunAsync<bool>(logger, clock, "CheckUnrecordedScheduledJob", async () =>
        {
            var policy = (await policies.ListAsync(ct)).SingleOrDefault(row => row.JobId == jobId);
            return policy is null || (policy.FollowsTimetable && !policy.IsStoppedAt(clock.GetUtcNow().UtcDateTime));
        });

    private async Task<Result<ScheduledJobStart>> BeginAsync(string jobId, DateTime nowUtc, CancellationToken ct)
    {
        var number = await runs.NextNumberAsync(ct);
        runs.Add(ScheduledJobRun.Start(number, jobId, nowUtc));
        return new ScheduledJobStart(number, null);
    }

    private async Task<bool> IsDueAsync(ScheduledJobDefinitionRow job, ScheduledJobPolicy? policy, DateTime nowUtc, CancellationToken ct)
    {
        if (policy is { FollowsTimetable: false } || policy?.IsPausedAt(nowUtc) == true) return false;
        var last = await runs.FindLastStartAsync(job.Id, ct);
        // Sin horario guardado ni corridas anteriores, le toca: es una instalación nueva o la deja otra versión.
        if (policy is null && last is null) return true;
        var since = policy?.DueSince(last) ?? last!.Value;
        return scheduler.Next(policy?.Timetable ?? ScheduledJobPolicyBuilder.Default(job), since, 1) is [var turn] && turn <= nowUtc;
    }

    private static JobRunReason? Objection(ScheduledJobPolicy? policy, ScheduledJobRun request, bool allowed, DateTime nowUtc) =>
        Stopped(policy, nowUtc)
            ?? (request.RequestedAtUtc < nowUtc - ScheduledJobPolicyBuilder.RequestLifetime ? JobRunReason.RequestExpired
                : allowed ? null : JobRunReason.RequesterNotAllowed);

    private static JobRunReason? Stopped(ScheduledJobPolicy? policy, DateTime nowUtc) =>
        policy?.IsPausedAt(nowUtc) == true ? JobRunReason.Paused
            : policy?.Mode == ScheduledJobMode.Disabled ? JobRunReason.TurnedOff : null;
}

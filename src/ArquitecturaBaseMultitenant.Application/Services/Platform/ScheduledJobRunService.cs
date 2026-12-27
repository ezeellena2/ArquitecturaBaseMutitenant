using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Platform;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Services.Platform;

/// <summary>Anota la corrida que obtuvo el bloqueo, conserva los intentos superpuestos y purga una tanda por final.</summary>
internal sealed class ScheduledJobRunService(IScheduledJobRunRepository runs, IUnitOfWork unitOfWork,
    TimeProvider clock, ILogger<ScheduledJobRunService> logger) : IScheduledJobRunService
{
    private const int RetentionDays = 90;
    private const int BatchSize = 500;

    public Task<Result<long>> StartAsync(string jobId, CancellationToken ct) =>
        OperationLog.RunAsync<long>(logger, clock, "StartScheduledJobRun", () =>
            unitOfWork.ExecuteInTransactionAsync(async token =>
            {
                var nowUtc = clock.GetUtcNow().UtcDateTime;
                await runs.InterruptOpenAsync(jobId, nowUtc, token);
                var number = await runs.NextNumberAsync(token);
                runs.Add(ScheduledJobRun.Start(number, jobId, nowUtc));
                return Result.Success(number);
            }, CommitPolicy.OnSuccess, ct));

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

    public Task<Result> SkipAsync(string jobId, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "SkipScheduledJobRun", () =>
            unitOfWork.ExecuteInTransactionAsync(async token =>
            {
                var nowUtc = clock.GetUtcNow().UtcDateTime;
                var run = ScheduledJobRun.Start(await runs.NextNumberAsync(token), jobId, nowUtc);
                run.Finish(new ScheduledJobResult(JobRunOutcome.Skipped, JobRunReason.AlreadyRunning), nowUtc);
                runs.Add(run);
                await runs.DeleteExpiredAsync(nowUtc.AddDays(-RetentionDays), BatchSize, token);
                return Result.Success();
            }, CommitPolicy.OnSuccess, ct));
}

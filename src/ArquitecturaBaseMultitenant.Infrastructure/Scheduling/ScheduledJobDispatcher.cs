using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Platform;
using ArquitecturaBaseMultitenant.Domain.Results;
using Hangfire;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Infrastructure.Scheduling;

/// <summary>
/// Único punto de entrada que Hangfire persiste en sus tablas (<c>ScheduledJobDispatcher.RunAsync(jobId, ct)</c>).
/// Su nombre y su firma no cambian nunca para permitir convivencia entre dos versiones durante un despliegue (ADR 0060 y 0076 §5).
/// </summary>
public sealed partial class ScheduledJobDispatcher
{
    private static readonly Func<ILogger, long, IDisposable?> RunScope =
        LoggerMessage.DefineScope<long>("ScheduledJobRun:{ScheduledJobRun}");

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ScheduledJobCatalog _catalog;
    private readonly ILogger<ScheduledJobDispatcher> _logger;
    private readonly JobStorage? _jobStorage;
    private readonly ScheduledJobCatalogSync? _schedules;

    internal ScheduledJobDispatcher(
        IServiceScopeFactory scopeFactory,
        ScheduledJobCatalog catalog,
        ILogger<ScheduledJobDispatcher> logger,
        JobStorage? jobStorage = null,
        ScheduledJobCatalogSync? schedules = null)
    {
        _scopeFactory = scopeFactory;
        _catalog = catalog;
        _logger = logger;
        _jobStorage = jobStorage;
        _schedules = schedules;
    }

    [AutomaticRetry(Attempts = 0)]
    [SkipWhenRunning]
    public async Task RunAsync(string jobId, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(jobId) || !_catalog.TryGet(jobId, out var descriptor))
        {
            LogUnknownJobSkipped(_logger, jobId ?? string.Empty);
            return;
        }

        var leaseToken = (_jobStorage as ScheduledJobStorage)?.Locks.GetLeaseToken(jobId) ?? CancellationToken.None;
        using var linkedCts = leaseToken.CanBeCanceled
            ? CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, leaseToken)
            : null;
        var effectiveToken = linkedCts?.Token ?? cancellationToken;

        var start = await RecordAsync(jobId, (service, token) => service.StartAsync(jobId, token)) as Result<ScheduledJobStart>;
        if (!await ShouldRunAsync(descriptor, start, effectiveToken)) return;
        var number = start?.Value.Number;
        using var run = number is { } id ? RunScope(_logger, id) : null;
        var result = new ScheduledJobResult(JobRunOutcome.Failed, JobRunReason.ExecutionFailed);
        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var job = (IScheduledJob)scope.ServiceProvider.GetRequiredService(descriptor.JobType);
            var reported = await job.RunAsync(effectiveToken);

            if (leaseToken.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
            {
                throw new InvalidOperationException("Scheduled job advisory lock session dropped before completion.");
            }

            result = reported;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            result = new(JobRunOutcome.Failed, JobRunReason.Interrupted);
            throw;
        }
        catch (Exception exception)
        {
            result = new(JobRunOutcome.Failed, leaseToken.IsCancellationRequested
                ? JobRunReason.Interrupted
                : JobRunReason.ExecutionFailed);
            ExceptionLog.Write(_logger, jobId, exception);
            throw new ScheduledJobFailedException(jobId, exception.GetType().Name);
        }
        finally
        {
            if (number is { } started)
                await RecordAsync(jobId, (service, token) => service.FinishAsync(started, result, token));
        }

        if (result.Outcome == JobRunOutcome.Failed || result.FailedScopes > 0)
            throw new ScheduledJobFailedException(jobId, result.Reason?.ToString() ?? nameof(JobRunOutcome.Failed));
    }

    // No poder anotar no frena la limpieza, salvo que el horario guardado diga que está frenada o no se pueda leer.
    private async Task<bool> ShouldRunAsync(ScheduledJobDescriptor job, Result<ScheduledJobStart>? start, CancellationToken ct)
    {
        if (start is not null)
        {
            // Lo disparó una versión que repuso otro horario: se vuelve a poner el guardado.
            if (start.Value.SkipReason == JobRunReason.NotDue && _schedules is not null) await _schedules.SyncAsync(ct);
            return start.Value.SkipReason is null;
        }

        if (job.AllowedModes.Count == 0) return true;
        return await RecordAsync(job.Id, (service, token) => service.CanRunUnrecordedAsync(job.Id, token)) is Result<bool> allowed
            ? allowed.Value
            : throw new ScheduledJobFailedException(job.Id, "ScheduleUnavailable");
    }

    // El cierre también se intenta al apagar la copia. El registro nunca comparte el alcance ni el token del trabajo.
    private async Task<Result?> RecordAsync<TResult>(
        string jobId, Func<IScheduledJobRunService, CancellationToken, Task<TResult>> write) where TResult : Result
    {
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
            var result = await InScopeAsync(timeout.Token).WaitAsync(timeout.Token);
            if (result.IsFailure) LogRecordingFailure(_logger, jobId, result.Error.Code);
            else return result;
        }
        catch (Exception exception)
        {
            ExceptionLog.Write(_logger, jobId, exception);
        }

        return null;

        async Task<TResult> InScopeAsync(CancellationToken token)
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            return await write(scope.ServiceProvider.GetRequiredService<IScheduledJobRunService>(), token);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Unable to record scheduled job {JobId}: {Code}")]
    private static partial void LogRecordingFailure(ILogger logger, string jobId, string code);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Skipped unknown scheduled job '{JobId}' not registered in this replica.")]
    private static partial void LogUnknownJobSkipped(ILogger logger, string jobId);
}

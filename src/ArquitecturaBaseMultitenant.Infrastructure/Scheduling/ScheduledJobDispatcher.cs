using ArquitecturaBaseMultitenant.Application.Common.Logging;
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
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ScheduledJobCatalog _catalog;
    private readonly ILogger<ScheduledJobDispatcher> _logger;
    private readonly JobStorage? _jobStorage;

    internal ScheduledJobDispatcher(
        IServiceScopeFactory scopeFactory,
        ScheduledJobCatalog catalog,
        ILogger<ScheduledJobDispatcher> logger,
        JobStorage? jobStorage = null)
    {
        _scopeFactory = scopeFactory;
        _catalog = catalog;
        _logger = logger;
        _jobStorage = jobStorage;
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

        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var job = (IScheduledJob)scope.ServiceProvider.GetRequiredService(descriptor.JobType);
            await job.RunAsync(effectiveToken);

            if (leaseToken.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
            {
                throw new InvalidOperationException("Scheduled job advisory lock session dropped before completion.");
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            ExceptionLog.Write(_logger, jobId, exception);
            throw new ScheduledJobFailedException(jobId, exception.GetType().Name);
        }
    }

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Skipped unknown scheduled job '{JobId}' not registered in this replica.")]
    private static partial void LogUnknownJobSkipped(ILogger logger, string jobId);
}

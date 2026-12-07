using Hangfire;
using Hangfire.Common;
using Hangfire.Storage;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Infrastructure.Scheduling;

/// <summary>
/// Sincroniza en un solo paso al arrancar el catálogo de <see cref="IScheduledJob"/> registrados con Hangfire en UTC y
/// elimina con <see cref="IRecurringJobManager.RemoveIfExists"/> los que ya no están declarados (ADR 0076 §5 y §8).
/// </summary>
internal sealed partial class ScheduledJobCatalogSync(
    JobStorage jobStorage,
    IRecurringJobManager recurringJobs,
    ScheduledJobCatalog catalog,
    ILogger<ScheduledJobCatalogSync> logger) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken) => SyncAsync(cancellationToken);

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task SyncAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        HashSet<string> existingIds;
        using (var connection = jobStorage.GetConnection())
        {
            existingIds = connection.GetRecurringJobs()
                .Select(job => job.Id)
                .ToHashSet(StringComparer.Ordinal);
        }

        foreach (var existingId in existingIds)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!catalog.Contains(existingId))
            {
                recurringJobs.RemoveIfExists(existingId);
                LogRemovedJob(logger, existingId);
            }
        }

        var options = new RecurringJobOptions { TimeZone = TimeZoneInfo.Utc };
        foreach (var descriptor in catalog.All)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var jobId = descriptor.Id;
            recurringJobs.AddOrUpdate(
                jobId,
                Job.FromExpression<ScheduledJobDispatcher>(dispatcher => dispatcher.RunAsync(jobId, CancellationToken.None)),
                descriptor.Cron,
                options);
        }

        return Task.CompletedTask;
    }

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "Removed undeclared scheduled job '{JobId}' from Hangfire recurring catalog.")]
    private static partial void LogRemovedJob(ILogger logger, string jobId);
}

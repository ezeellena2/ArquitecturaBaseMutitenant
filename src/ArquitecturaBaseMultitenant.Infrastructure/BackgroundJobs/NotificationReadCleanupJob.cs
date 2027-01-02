using System.Resources;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Platform;
using ArquitecturaBaseMultitenant.Infrastructure.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;

/// <summary>
/// Borra una vez por día qué avisos de la campana se abrieron hace más de 90 días (base de la 12) y las novedades vencidas de cada
/// organización, también de una suspendida, en tandas y con un scope por tanda, hasta que no queda ninguno o se termina el presupuesto de <see cref="CleanupDrain"/>.
/// </summary>
internal sealed partial class NotificationReadCleanupJob(
    IServiceScopeFactory scopes,
    TenantJobRunner runner,
    TimeProvider clock,
    ILogger<NotificationReadCleanupJob> logger) : IScheduledJob
{
    public static string Id => "notifications.read-cleanup";

    public static string Function => "notifications";
    public static ResourceManager Texts => WorkTexts.ResourceManager;
    public static string Cron => "25 3 * * *";

    public async Task<ScheduledJobResult> RunAsync(CancellationToken ct)
    {
        var progress = new CleanupProgress();
        CleanupLane reads = async token =>
        {
            await using var scope = scopes.CreateAsyncScope();
            var removed = await scope.ServiceProvider.GetRequiredService<INotificationService>().CleanupExpiredReadsAsync(token);
            if (removed.IsFailure)
            {
                LogFailed(logger, removed.Error.Code);
                return progress.StopFailed();
            }

            progress.Affected += removed.Value;
            return removed.Value != 0;
        };

        try
        {
            var entries = await runner.DiscoverLanesAsync(
                async (services, token) => (await services.GetRequiredService<INoticeHistoryService>().ListOrganizationsWithExpiredAsync(token)).Value,
                async (services, token) =>
                {
                    var removed = (await services.GetRequiredService<INoticeHistoryService>().CleanupExpiredAsync(token)).Value;
                    progress.Affected += removed;
                    return removed != 0;
                }, ct);
            var completed = await CleanupDrain.RunAllAsync(clock, [reads, .. entries],
                exception => ExceptionLog.Write(logger, Id, exception), ct);
            if (!completed) CleanupDrain.LogUnfinished(logger, Id);
            return progress.Finish(completed);
        }
        finally
        {
            if (progress.Affected > 0) LogRemoved(logger, progress.Affected);
        }
    }

    // Cuántas filas, nunca cuáles.
    [LoggerMessage(Level = LogLevel.Information, Message = "Notification read cleanup removed {Count} rows")]
    private static partial void LogRemoved(ILogger logger, long count);

    [LoggerMessage(Level = LogLevel.Error, Message = "Notification read cleanup failed: {Failure}")]
    private static partial void LogFailed(ILogger logger, string failure);
}

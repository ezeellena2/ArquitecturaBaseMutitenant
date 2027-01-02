using System.Resources;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Platform;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;

/// <summary>
/// Retira una vez por día los contadores durables de cuotas con la ventana terminada (E9): un carril de
/// <see cref="CleanupDrain"/> para los globales y uno por organización.
/// </summary>
internal sealed class RateLimitCounterCleanupJob(
    IServiceScopeFactory scopes,
    TenantJobRunner runner,
    TimeProvider clock,
    ILogger<RateLimitCounterCleanupJob> logger) : IScheduledJob
{
    private const int BatchSize = 1000;

    public static string Id => "rate-limit.counter-cleanup";

    public static string Function => "limits";
    public static ResourceManager Texts => WorkTexts.ResourceManager;
    public static string Cron => "0 3 * * *";
    public static IReadOnlyList<ScheduledJobMode> AllowedModes { get; } = [ScheduledJobMode.Automatic, ScheduledJobMode.Manual, ScheduledJobMode.Disabled];

    public async Task<ScheduledJobResult> RunAsync(CancellationToken ct)
    {
        var progress = new CleanupProgress();
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        CleanupLane global = async token =>
        {
            await using var scope = scopes.CreateAsyncScope();
            return Count(await scope.ServiceProvider.GetRequiredService<IRateLimitService>().CleanupExpiredAsync(BatchSize, token));
        };
        CleanupLane[] lanes =
        [
            global,
            .. await runner.DiscoverLanesAsync(
                (services, token) => services.GetRequiredService<IWindowQuotaCounterRepository>()
                    .ListOrganizationsWithExpiredAsync(nowUtc, token),
                async (services, token) =>
                {
                    var removed = await services.GetRequiredService<IRateLimitService>()
                        .DeleteTenantExpiredBatchAsync(nowUtc, BatchSize, token);
                    return Count(removed);
                }, ct),
        ];

        var completed = await CleanupDrain.RunScheduledAsync(clock, lanes, progress, logger, Id, ct);
        return progress.Finish(completed);

        bool Count(Result<int> removed)
        {
            if (removed.IsFailure) return progress.StopFailed();
            progress.Affected += removed.Value;
            return removed.Value == BatchSize;
        }
    }
}

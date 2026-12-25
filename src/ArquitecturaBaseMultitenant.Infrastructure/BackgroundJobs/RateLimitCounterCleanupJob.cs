using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Infrastructure.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;

/// <summary>
/// Retira una vez por hora los contadores durables de cuotas con la ventana terminada (E9): un carril de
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

    public static string Cron => "35 * * * *";

    public async Task RunAsync(CancellationToken ct)
    {
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        CleanupLane global = async token =>
        {
            await using var scope = scopes.CreateAsyncScope();
            var more = await scope.ServiceProvider.GetRequiredService<IRateLimitService>().CleanupExpiredAsync(token);
            return more.IsSuccess && more.Value;
        };
        CleanupLane[] lanes =
        [
            global,
            .. (await FindTenantsAsync(nowUtc, ct)).Select(tenantId => runner.Lane(tenantId, async (services, token) =>
            {
                var removed = await services.GetRequiredService<IRateLimitService>()
                    .DeleteTenantExpiredBatchAsync(nowUtc, BatchSize, token);
                return removed.IsSuccess && removed.Value == BatchSize;
            })),
        ];

        await CleanupDrain.RunAsync(clock, lanes, ct, Log);
    }

    // Si no se puede saber cuáles tienen vencidos, los globales se limpian igual.
    private async Task<IReadOnlyList<Guid>> FindTenantsAsync(DateTime nowUtc, CancellationToken ct)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            return await scope.ServiceProvider.GetRequiredService<IWindowQuotaCounterRepository>()
                .ListOrganizationsWithExpiredAsync(nowUtc, ct);
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            Log(exception);
            return [];
        }
    }

    private void Log(Exception exception) => ExceptionLog.Write(logger, nameof(RateLimitCounterCleanupJob), exception);
}

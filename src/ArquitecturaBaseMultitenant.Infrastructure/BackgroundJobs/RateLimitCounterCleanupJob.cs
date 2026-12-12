using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Infrastructure.Scheduling;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;

/// <summary>Retira una vez por hora los contadores durables de cuotas con la ventana terminada (E9).</summary>
internal sealed class RateLimitCounterCleanupJob(IServiceScopeFactory scopes, TenantJobRunner runner, TimeProvider clock) : IScheduledJob
{
    private const int BatchSize = 1000;
    private const int MaxBatches = 50;

    public static string Id => "rate-limit.counter-cleanup";

    public static string Cron => "35 * * * *";

    public async Task RunAsync(CancellationToken ct)
    {
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        IReadOnlyList<Guid> tenants;
        await using (var scope = scopes.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            await services.GetRequiredService<IRateLimitService>().CleanupExpiredAsync(ct);
            tenants = await services.GetRequiredService<IWindowQuotaCounterRepository>().ListOrganizationsWithExpiredAsync(nowUtc, ct);
        }

        await runner.RunAsync(tenants, (services, token) => DeleteTenantBucketsAsync(services, nowUtc, token), ct);
    }

    private static async Task DeleteTenantBucketsAsync(IServiceProvider services, DateTime nowUtc, CancellationToken ct)
    {
        var rateLimits = services.GetRequiredService<IRateLimitService>();
        for (var batch = 0; batch < MaxBatches && !ct.IsCancellationRequested; batch++)
        {
            var removed = await rateLimits.DeleteTenantExpiredBatchAsync(nowUtc, BatchSize, ct);
            if (removed.IsFailure || removed.Value < BatchSize) break;
        }
    }
}

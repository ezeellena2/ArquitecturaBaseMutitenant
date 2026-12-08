using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Infrastructure.Scheduling;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;

/// <summary>Retira una vez por hora los contadores durables de cuotas con la ventana terminada (E9).</summary>
internal sealed class RateLimitCounterCleanupJob(IServiceScopeFactory scopes) : IScheduledJob
{
    public static string Id => "rate-limit.counter-cleanup";

    public static string Cron => "35 * * * *";

    public async Task RunAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IRateLimitService>().CleanupExpiredAsync(ct);
    }
}

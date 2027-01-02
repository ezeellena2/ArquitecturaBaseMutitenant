using ArquitecturaBaseMultitenant.Domain.Platform;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;

/// <summary>Un trabajo con horario diario no corre dos veces seguidas. Para anotar otra corrida, la prueba deja pasar un día.</summary>
internal static class ScheduledJobHistory
{
    internal static async Task PassADayAsync(IServiceProvider services, string jobId, CancellationToken ct)
    {
        await using var scope = services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<ScheduledJobRun>()
            .Where(run => run.JobId == jobId && run.FinishedAtUtc != null && run.StartedAtUtc != null)
            .ExecuteUpdateAsync(set => set
                .SetProperty(run => run.StartedAtUtc, run => run.StartedAtUtc!.Value.AddDays(-1))
                .SetProperty(run => run.FinishedAtUtc, run => run.FinishedAtUtc!.Value.AddDays(-1)), ct);
    }
}

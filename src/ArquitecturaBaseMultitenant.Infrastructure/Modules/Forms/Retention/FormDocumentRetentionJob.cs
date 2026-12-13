using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Scheduling;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Retention;

internal sealed class FormDocumentRetentionJob(IServiceScopeFactory scopes, TenantJobRunner tenants, TimeProvider clock)
    : IScheduledJob
{
    public static string Id => "forms.document-retention";
    public static string Cron => "11,26,41,56 * * * *";

    public async Task RunAsync(CancellationToken ct)
    {
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        using var executionBudget = new CancellationTokenSource(TimeSpan.FromMinutes(10), clock);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, executionBudget.Token);
        try
        {
            IReadOnlyList<Guid> due;
            await using (var listing = scopes.CreateAsyncScope())
                due = await listing.ServiceProvider.GetRequiredService<IFormDocumentRetentionRepository>()
                    .ListDueTenantIdsAsync(nowUtc, linked.Token);
            await tenants.RunResolvedBusinessesAsync(due, async (services, token) =>
            {
                var retention = services.GetRequiredService<IFormDocumentRetentionService>();
                while (!token.IsCancellationRequested)
                {
                    var processed = await retention.ProcessBatchAsync(nowUtc, token);
                    if (processed.IsFailure || processed.Value == 0) return;
                }
            }, linked.Token);
        }
        catch (OperationCanceledException) when (executionBudget.IsCancellationRequested && !ct.IsCancellationRequested)
        {
            // La próxima pasada retoma el trabajo confirmado que todavía quede pendiente.
        }
    }
}

using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk;

/// <summary>
/// Al arrancar y al recuperar la cola, descubre por páginas solo organizaciones habilitadas con trabajo.
/// Incluye los reclamos de una copia caída aunque su reserva todavía no haya vencido.
/// </summary>
internal sealed class HelpdeskSafetyNetParticipant(IServiceScopeFactory scopes, TenantJobRunner tenants,
    HelpdeskAvailability availability, TimeProvider clock, ILogger<HelpdeskSafetyNetParticipant> logger)
    : IBackgroundSafetyNetParticipant
{
    private const int PageSize = 100;

    public async Task RunAsync(DateTime? startedAtUtc, CancellationToken cancellationToken)
    {
        if (!availability.IsEnabled) return;
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var cutoffUtc = startedAtUtc ?? nowUtc.AddMinutes(-1);
        var lanes = new List<CleanupLane>();
        await StartupRecovery.RunAsync(scopes, PageSize, ReadAsync, (_, ids, _) =>
        {
            foreach (var id in ids)
                lanes.Add(tenants.Lane(id, ResumeAsync, rethrow: true));
            return Task.FromResult(Result.Success());
        }, cancellationToken);
        if (!await CleanupDrain.RunAllAsync(clock, lanes, _ => { }, cancellationToken))
            CleanupDrain.LogUnfinished(logger, nameof(HelpdeskSafetyNetParticipant));

        async Task<IReadOnlyList<RecoveryPosition>> ReadAsync(IServiceProvider services, RecoveryPosition? after, CancellationToken ct)
        {
            var repository = services.GetRequiredService<IHelpdeskSyncRepository>();
            var ids = await repository.ListOrganizationsAsync(cutoffUtc, nowUtc, after?.Id ?? Guid.Empty, PageSize, ct);
            return ids.Select(id => new RecoveryPosition(id, cutoffUtc, WaitingForCapacity: false)).ToArray();
        }
    }

    private static async Task<bool> ResumeAsync(IServiceProvider services, CancellationToken ct)
    {
        await services.GetRequiredService<IHelpdeskSyncService>().ResumeAsync(ct);
        return false;
    }
}

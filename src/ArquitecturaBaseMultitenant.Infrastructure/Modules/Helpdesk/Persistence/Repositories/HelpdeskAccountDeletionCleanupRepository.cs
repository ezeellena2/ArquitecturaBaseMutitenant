using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk.Persistence.Repositories;

/// <summary>Aplica RemoveAuthor en bloque a todos los períodos de la cuenta. La baja no renueva la retención.</summary>
internal sealed class HelpdeskAccountDeletionCleanupRepository(ApplicationDbContext db, ITenantContext tenant)
    : IHelpdeskAccountDeletionCleanupRepository
{
    public async Task<bool> ForgetAuthorAsync(Guid userId, CancellationToken ct)
    {
        db.RequireTransaction();
        var tenantId = tenant.RequiredTenantId;
        var updated = await db.Set<HelpdeskRequest>()
            .Where(row => row.TenantId == tenantId && row.AuthorId == userId)
            .ExecuteUpdateAsync(update => update
                .SetProperty(row => row.AuthorId, (Guid?)null)
                .SetProperty(row => row.AuthorPeriodId, (Guid?)null)
                .SetProperty(row => row.DeliveryState, row => row.JiraId == null ? HelpdeskDeliveryState.Stopped : row.DeliveryState)
                .SetProperty(row => row.Revision, row => row.Revision + 1)
                .SetProperty(row => row.NextAttemptAtUtc, row => row.LastChangedAtUtc), ct);
        await ClearAsync(userId, null, ct);
        return updated > 0;
    }

    public Task RemoveParticipationAsync(Guid userId, Guid periodId, CancellationToken ct) => ClearAsync(userId, periodId, ct);

    private async Task ClearAsync(Guid userId, Guid? periodId, CancellationToken ct)
    {
        db.RequireTransaction();
        var tenantId = tenant.RequiredTenantId;
        // El período viejo deja de autorizar la carga. Al salir se conserva solo el cómputo horario
        // de la cuenta hasta purgar el temporal. La baja desvincula también la cuenta.
        var grants = db.Set<HelpdeskVideoGrant>().Where(row => row.TenantId == tenantId && row.UserId == userId);
        if (periodId is { } ended)
            await grants.Where(row => row.PeriodId == ended).ExecuteUpdateAsync(update =>
                update.SetProperty(row => row.PeriodId, Guid.Empty), ct);
        else
            await grants.ExecuteUpdateAsync(update => update.SetProperty(row => row.PeriodId, Guid.Empty)
                .SetProperty(row => row.UserId, Guid.Empty), ct);
        var links = db.Set<HelpdeskParticipant>().Where(row => row.TenantId == tenantId && row.UserId == userId);
        var choices = db.Set<HelpdeskNoticePreference>().Where(row => row.TenantId == tenantId && row.UserId == userId);
        if (periodId is { } period)
        {
            links = links.Where(row => row.PeriodId == period);
            choices = choices.Where(row => row.PeriodId == period);
        }
        // La FK retira las entregas de cada participación. Hay una preferencia por período y la guarda la misma unidad de trabajo.
        await links.ExecuteDeleteAsync(ct);
        db.Set<HelpdeskNoticePreference>().RemoveRange(await choices.AsTracking().ToListAsync(ct));
    }
}

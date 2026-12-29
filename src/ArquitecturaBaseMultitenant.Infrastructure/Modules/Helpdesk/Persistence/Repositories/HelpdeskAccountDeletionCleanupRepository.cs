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

    private Task<int> ClearAsync(Guid userId, Guid? periodId, CancellationToken ct)
    {
        db.RequireTransaction();
        var tenantId = tenant.RequiredTenantId;
        var links = db.Set<HelpdeskParticipant>().Where(row => row.TenantId == tenantId && row.UserId == userId);
        if (periodId is { } period) links = links.Where(row => row.PeriodId == period);
        return links.ExecuteDeleteAsync(ct);
    }
}

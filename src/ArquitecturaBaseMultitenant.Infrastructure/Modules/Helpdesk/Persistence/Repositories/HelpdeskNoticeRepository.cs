using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk.Persistence.Repositories;

/// <summary>Usa el mismo bloqueo que la sincronización para no perder el último acuse entre dos pestañas.</summary>
internal sealed class HelpdeskNoticeRepository(ApplicationDbContext db, ITenantContext tenant, IHelpdeskSyncRepository requests)
    : IHelpdeskNoticeRepository
{
    public async Task<HelpdeskSeenRow?> LockAsync(HelpdeskMemberAccess member, Guid requestId, CancellationToken ct)
    {
        var tenantId = tenant.RequiredTenantId;
        if (member.TenantId != tenantId || !member.CanRequest ||
            await requests.LockAsync(requestId, ct) is not { } request) return null;

        var participant = await db.Set<HelpdeskParticipant>().AsTracking().SingleOrDefaultAsync(row =>
            row.TenantId == tenantId && row.RequestId == requestId && row.UserId == member.UserId && row.PeriodId == member.PeriodId, ct);
        return participant is not null && member.Policy.CanFollow(request.GetScope(), participates: true)
            ? new(participant, request.ConversationRevision) : null;
    }
}

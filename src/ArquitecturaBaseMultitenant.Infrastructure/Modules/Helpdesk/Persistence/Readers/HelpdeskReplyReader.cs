using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk.Persistence.Readers;

/// <summary>Proyecta las últimas respuestas vigentes de Soporte sin registrar una visita a la conversación.</summary>
internal sealed class HelpdeskReplyReader(ApplicationDbContext db, ITenantContext tenant) : IHelpdeskReplyReader
{
    public Task<HelpdeskThreadScopeRow?> SharedScopeAsync(Guid requestId, CancellationToken ct)
    {
        var tenantId = tenant.RequiredTenantId;
        return db.Set<HelpdeskRequest>().AsNoTracking()
            .Where(r => r.TenantId == tenantId && r.Id == requestId && r.Visibility == HelpdeskVisibility.Shared
                && r.Status != HelpdeskRequestStatus.Deleted)
            .Select(r => new HelpdeskThreadScopeRow(new HelpdeskRequestScope(r.TenantId, r.AuthorId, r.AuthorPeriodId,
                r.Visibility, r.Status), r.ConversationRevision, false))
            .SingleOrDefaultAsync(ct);
    }

    public async Task<IReadOnlyList<HelpdeskMessageRow>> LatestAsync(Guid requestId, int limit, CancellationToken ct)
    {
        var tenantId = tenant.RequiredTenantId;
        return await db.Set<HelpdeskMessage>().AsNoTracking()
            .Where(m => m.TenantId == tenantId && m.RequestId == requestId && m.FromSupport && m.AuthorId == null
                && m.DeliveryState == HelpdeskDeliveryState.Delivered && m.Text != null && m.FactRevision != null
                && db.Set<HelpdeskFact>().Any(f => f.TenantId == tenantId && f.RequestId == requestId
                    && f.Revision == m.FactRevision && f.Kind == HelpdeskFactKind.Reply && f.WithdrawnAtUtc == null))
            .OrderByDescending(m => m.CreatedAtUtc).ThenByDescending(m => m.Id)
            .Take(Math.Clamp(limit, 0, IHelpdeskReplyReader.MaxReplies))
            .Select(m => new HelpdeskMessageRow(null, new HelpdeskMessageResponse(m.Id, null, m.FromSupport,
                m.Text!, m.CreatedAtUtc, m.EditedAtUtc, m.DeliveryState))).ToListAsync(ct);
    }
}

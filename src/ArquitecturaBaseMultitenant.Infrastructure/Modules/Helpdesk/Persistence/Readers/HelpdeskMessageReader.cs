using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk.Persistence.Readers;

/// <summary>Recorre el hilo en orden de presentación. Una respuesta demorada puede tener una revisión anterior a la última visible.</summary>
internal sealed class HelpdeskMessageReader(ApplicationDbContext db, ITenantContext tenant) : IHelpdeskMessageReader
{
    public Task<HelpdeskThreadScopeRow?> ScopeAsync(Guid requestId, HelpdeskMemberAccess member, CancellationToken ct)
    {
        var tenantId = tenant.RequiredTenantId;
        if (member.TenantId != tenantId) return Task.FromResult<HelpdeskThreadScopeRow?>(null);
        return db.Set<HelpdeskRequest>().AsNoTracking()
            .Where(r => r.TenantId == tenantId && r.Id == requestId)
            .Select(r => new HelpdeskThreadScopeRow(new HelpdeskRequestScope(r.TenantId, r.AuthorId, r.AuthorPeriodId,
                r.Visibility, r.Status), r.ConversationRevision, db.Set<HelpdeskParticipant>().Any(p =>
                    p.TenantId == tenantId && p.RequestId == requestId && p.UserId == member.UserId && p.PeriodId == member.PeriodId)))
            .SingleOrDefaultAsync(ct);
    }

    public async Task<HelpdeskMessagePageRow> PageAsync(Guid requestId, string? after, int limit, long revision, CancellationToken ct)
    {
        var tenantId = tenant.RequiredTenantId;
        var visible = db.Set<HelpdeskMessage>().AsNoTracking()
            .Where(m => m.TenantId == tenantId && m.RequestId == requestId && m.Text != null);
        if (after is not null)
        {
            if (!CursorCodec.TryDecode(after, out var cursor)) throw new InvalidCursorException();
            visible = visible.Where(m => m.CreatedAtUtc > cursor.SortUtc
                || m.CreatedAtUtc == cursor.SortUtc && m.Id.CompareTo(cursor.Id) > 0);
        }
        var rows = await visible.OrderBy(m => m.CreatedAtUtc).ThenBy(m => m.Id).Take(limit + 1)
            .Select(m => new HelpdeskMessageRow(m.AuthorId, new HelpdeskMessageResponse(m.Id, null, m.FromSupport,
                m.Text!, m.CreatedAtUtc, m.EditedAtUtc, m.DeliveryState))).ToListAsync(ct);
        if (rows.Count <= limit) return new(rows, null, revision);

        rows.RemoveAt(limit);
        var last = rows[^1].Item;
        var remaining = await visible.Where(m => m.CreatedAtUtc > last.CreatedAtUtc
                || m.CreatedAtUtc == last.CreatedAtUtc && m.Id.CompareTo(last.Id) > 0)
            .MinAsync(m => m.FactRevision, ct);
        return new(rows, CursorCodec.Encode(last.CreatedAtUtc, last.Id), remaining is { } next ? next - 1 : revision);
    }
}

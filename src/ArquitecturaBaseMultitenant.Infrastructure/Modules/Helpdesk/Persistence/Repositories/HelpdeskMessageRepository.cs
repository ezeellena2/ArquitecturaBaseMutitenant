using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk.Persistence.Repositories;

/// <summary>Los textos son del pedido. La baja retira la identidad en todos sus períodos y frena nuevas salidas.</summary>
internal sealed class HelpdeskMessageRepository(ApplicationDbContext db, ITenantContext tenant) : IHelpdeskMessageRepository
{
    public void Add(HelpdeskMessage message)
    {
        db.RequireTransaction();
        db.Add(message);
    }

    public void AddParticipant(HelpdeskParticipant participant)
    {
        db.RequireTransaction();
        db.Add(participant);
    }

    public Task<HelpdeskMessage?> FindOwnAsync(Guid messageId, Guid userId, Guid periodId, CancellationToken ct)
    {
        var tenantId = tenant.RequiredTenantId;
        return db.Set<HelpdeskMessage>().AsNoTracking()
            .SingleOrDefaultAsync(m => m.TenantId == tenantId && m.Id == messageId && m.AuthorId == userId
                && m.AuthorPeriodId == periodId && !m.FromSupport && m.Text != null, ct);
    }

    public Task<HelpdeskMessage?> NextAsync(Guid requestId, CancellationToken ct)
    {
        db.RequireTransaction();
        var tenantId = tenant.RequiredTenantId;
        foreach (var entry in db.ChangeTracker.Entries<HelpdeskMessage>().Where(e => e.State == EntityState.Unchanged).ToArray())
            entry.State = EntityState.Detached;
        return db.Set<HelpdeskMessage>()
            .Where(m => m.TenantId == tenantId && m.RequestId == requestId && m.AuthorId != null && !m.FromSupport
                && m.Text != null && (m.DeliveryState == HelpdeskDeliveryState.Pending || m.DeliveryState == HelpdeskDeliveryState.Uncertain))
            .OrderBy(m => m.CreatedAtUtc).ThenBy(m => m.Id).FirstOrDefaultAsync(ct);
    }

    public void AddFact(HelpdeskFact fact)
    {
        db.RequireTransaction();
        db.Add(fact);
    }

    public Task<string[]> KnownAsync(Guid requestId, string[] sourceIds, CancellationToken ct)
    {
        var tenantId = tenant.RequiredTenantId;
        return db.Set<HelpdeskFact>().AsNoTracking()
            .Where(f => f.TenantId == tenantId && f.RequestId == requestId && sourceIds.Contains(f.SourceId))
            .Select(f => f.SourceId).ToArrayAsync(ct);
    }

    public async Task<IReadOnlyList<(HelpdeskFact Fact, HelpdeskMessage Message)>> PublishedAsync(Guid requestId,
        Guid? after, CancellationToken ct)
    {
        db.RequireTransaction();
        var tenantId = tenant.RequiredTenantId;
        var messages = db.Set<HelpdeskMessage>().Where(m => m.TenantId == tenantId && m.RequestId == requestId && m.FromSupport);
        if (after.HasValue) messages = messages.Where(m => m.Id.CompareTo(after.Value) > 0);
        var rows = await (from message in messages
                          join fact in db.Set<HelpdeskFact>().Where(f => f.TenantId == tenantId && f.RequestId == requestId)
                              on message.FactRevision equals fact.Revision
                          orderby message.Id
                          select new { Fact = fact, Message = message })
            .Take(IHelpdeskMessageRepository.BatchSize).ToArrayAsync(ct);
        return rows.Select(x => (x.Fact, x.Message)).ToArray();
    }

    public Task ForgetAuthorAsync(Guid userId, CancellationToken ct)
    {
        db.RequireTransaction();
        var tenantId = tenant.RequiredTenantId;
        return db.Set<HelpdeskMessage>()
            .Where(row => row.TenantId == tenantId && row.AuthorId == userId)
            .ExecuteUpdateAsync(update => update
                .SetProperty(row => row.AuthorId, (Guid?)null)
                .SetProperty(row => row.AuthorPeriodId, (Guid?)null)
                .SetProperty(row => row.DeliveryState, row => row.DeliveryState == HelpdeskDeliveryState.Delivered
                    ? HelpdeskDeliveryState.Delivered : HelpdeskDeliveryState.Stopped), ct);
    }
}

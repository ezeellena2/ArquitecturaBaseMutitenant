using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Readers;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk.Persistence.Repositories;

/// <summary>El pedido está bloqueado al incorporar el historial. La lectura final vuelve a exigir la misma participación.</summary>
internal sealed class HelpdeskNoticeDeliveryRepository(ApplicationDbContext db, ITenantContext tenant)
    : IHelpdeskNoticeDeliveryRepository
{
    public async Task<IReadOnlyList<HelpdeskNoticeSubscriber>> ListAsync(Guid requestId, Guid? after,
        DateTime nowUtc, CancellationToken ct)
    {
        db.RequireTransaction();
        var id = tenant.RequiredTenantId;
        var query = from p in db.Set<HelpdeskParticipant>().AsNoTracking()
                    join s in db.Set<HelpdeskNoticePreference>().AsNoTracking()
                        on new { p.TenantId, p.UserId, p.PeriodId } equals new { s.TenantId, s.UserId, s.PeriodId }
                    join m in MemberDirectoryReader.ActiveNoticePeriods(db, id)
                        on new { p.UserId, p.PeriodId } equals new { m.UserId, m.PeriodId }
                    where p.TenantId == id && p.RequestId == requestId && (p.MutedUntilUtc == null || p.MutedUntilUtc <= nowUtc)
                        && (s.Reply || s.Resolution || s.Reopening)
                    select new { p.UserId, p.PeriodId, s.Reply, s.Resolution, s.Reopening };
        if (after is { } last) query = query.Where(p => p.UserId.CompareTo(last) > 0);
        return await query.OrderBy(p => p.UserId).Take(PagedRequest.MaxPageSize)
            .Select(p => new HelpdeskNoticeSubscriber(p.UserId, p.PeriodId, new HelpdeskNoticeChoices(p.Reply, p.Resolution, p.Reopening)))
            .ToListAsync(ct);
    }

    public void Add(HelpdeskNoticeDelivery delivery)
    {
        db.RequireTransaction();
        db.Add(delivery);
    }
}

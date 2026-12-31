using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk.Persistence.Readers;

/// <summary>Agrupa los hechos vigentes del autor o seguidor de este período antes del límite de campana.</summary>
internal sealed class HelpdeskNoticeReader(ApplicationDbContext db, ITenantContext tenant) : IHelpdeskNoticeReader
{
    public async Task<IReadOnlyList<HelpdeskNoticeRow>> ListUnseenAsync(HelpdeskMemberAccess member, int limit, CancellationToken ct)
    {
        var tenantId = tenant.RequiredTenantId;
        if (!member.CanRequest || member.TenantId != tenantId) return [];
        var facts = db.Set<HelpdeskFact>().AsNoTracking()
            .Where(fact => fact.TenantId == tenantId && fact.WithdrawnAtUtc == null);
        var unseen =
            from participant in HelpdeskParticipationPolicy.Current(db, tenantId, member)
            join fact in facts on participant.RequestId equals fact.RequestId
            where fact.Revision > participant.SeenRevision
            group fact by new { fact.RequestId, fact.Episode } into episode
            select new { episode.Key.RequestId, episode.Key.Episode, Revision = episode.Max(row => row.Revision) };
        var latest =
            from fact in facts
            join last in unseen on new { fact.RequestId, fact.Episode, fact.Revision }
                equals new { last.RequestId, last.Episode, last.Revision }
            orderby fact.OccurredAtUtc descending, fact.RequestId, fact.Episode
            select new HelpdeskNoticeRow(fact.RequestId, fact.Episode, fact.Revision, fact.OccurredAtUtc);
        return await latest.Take(limit).ToListAsync(ct);
    }
}

using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk.Persistence.Repositories;

/// <summary>Relee la autoridad central bajo la clave del incidente. El resumen no contiene valores del registro.</summary>
internal sealed class HelpdeskIncidentProjectionRepository(ApplicationDbContext db, ITenantContext tenant)
    : IHelpdeskIncidentProjectionRepository
{
    public Task<HelpdeskIncidentWorkRow[]> DueAsync(HelpdeskRetentionWindow window, Guid after, int take, CancellationToken ct) =>
        db.Set<HelpdeskIncident>().AsNoTracking()
            .Where(x => x.Id.CompareTo(after) > 0 && (x.SummaryPending || x.LastChangedAtUtc <= window.InactiveBeforeUtc
                || x.ClosedAtUtc <= window.ClosedBeforeUtc))
            .OrderBy(x => x.Id).Take(take)
            .Select(x => new HelpdeskIncidentWorkRow(x.Id, new HelpdeskFailureKey(x.OrganizationId, x.Fingerprint),
                x.Occurrences, x.LastChangedAtUtc, false)).ToArrayAsync(ct);

    public async Task<HelpdeskIncident?> LockAsync(HelpdeskFailureKey key, bool tracking, CancellationToken ct)
    {
        db.RequireTransaction();
        if (tenant.TenantId != key.OrganizationId) return null;
        await db.AcquireAdvisoryLocksAsync([HelpdeskIncidentLocks.For(key)], ct);
        // La reserva anterior puede seguir en seguimiento cuando otra copia confirma una repetición.
        if (tracking && db.Set<HelpdeskIncident>().Local.SingleOrDefault(x =>
            x.OrganizationId == key.OrganizationId && x.Fingerprint == key.Fingerprint) is { } tracked)
            db.Entry(tracked).State = EntityState.Detached;
        var rows = db.Set<HelpdeskIncident>().Where(x => x.OrganizationId == key.OrganizationId && x.Fingerprint == key.Fingerprint);
        return await (tracking ? rows : rows.AsNoTracking()).SingleOrDefaultAsync(ct);
    }

    public async Task ProjectAsync(HelpdeskIncident source, bool withdraw, CancellationToken ct)
    {
        db.RequireTransaction();
        var id = tenant.RequiredTenantId;
        if (id != source.OrganizationId) throw new InvalidOperationException("Incident projection scope changed.");
        if (db.Set<HelpdeskIncidentSummary>().Local.SingleOrDefault(x => x.Id == source.Id) is { } previous)
            db.Entry(previous).State = EntityState.Detached;
        var row = await db.Set<HelpdeskIncidentSummary>().SingleOrDefaultAsync(x => x.TenantId == id && x.Id == source.Id, ct);
        if (withdraw)
        {
            if (row is not null) db.Remove(row);
        }
        else if (row is null)
            db.Add(HelpdeskIncidentSummary.From(source.Id, source.Reference, source.OccurredAtUtc, source.Status));
        else row.Update(source.Status);
    }

    public void Remove(HelpdeskIncident source)
    {
        db.RequireTransaction();
        if (tenant.TenantId != source.OrganizationId) throw new InvalidOperationException("Incident purge scope changed.");
        db.Remove(source);
    }
}

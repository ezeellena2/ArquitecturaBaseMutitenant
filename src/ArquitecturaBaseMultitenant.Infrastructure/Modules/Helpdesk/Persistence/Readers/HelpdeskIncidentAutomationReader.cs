using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk.Persistence.Readers;

/// <summary>Solo referencias centrales de Sistema. La lectura diaria avanza por clave sin traer diagnósticos ni seguir nuevas altas.</summary>
internal sealed class HelpdeskIncidentAutomationReader(ApplicationDbContext db, ITenantContext tenant)
{
    private IQueryable<HelpdeskIncident> Rows => db.Set<HelpdeskIncident>().AsNoTracking();

    internal Task<Guid?> FindAsync(HelpdeskFailureKey key, CancellationToken ct) =>
        tenant.TenantId != key.OrganizationId || key.OrganizationId == Guid.Empty
            ? Task.FromResult<Guid?>(null)
            : Rows.Where(x => x.OrganizationId == key.OrganizationId && x.Fingerprint == key.Fingerprint)
                .Select(x => (Guid?)x.Id).SingleOrDefaultAsync(ct);

    internal Task<Guid?> LastAsync(CancellationToken ct) =>
        tenant.TenantId.HasValue ? Task.FromResult<Guid?>(null)
            : Rows.OrderByDescending(x => x.Id).Select(x => (Guid?)x.Id).FirstOrDefaultAsync(ct);

    internal Task<HelpdeskIncidentTarget[]> PageAsync(Guid after, Guid through, int limit, CancellationToken ct) =>
        tenant.TenantId.HasValue ? Task.FromResult<HelpdeskIncidentTarget[]>([])
            : Rows.Where(x => x.Id.CompareTo(after) > 0 && x.Id.CompareTo(through) <= 0)
                .OrderBy(x => x.Id).Take(limit)
                .Select(x => new HelpdeskIncidentTarget(x.OrganizationId, x.Id)).ToArrayAsync(ct);
}

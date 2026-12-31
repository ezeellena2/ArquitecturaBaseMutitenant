using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk.Persistence.Readers;

/// <summary>Relee la revisión desde la organización activa sin conservar una entidad seguida hasta la escritura.</summary>
internal sealed class HelpdeskInterventionReader(ApplicationDbContext db, ITenantContext tenant) : IHelpdeskInterventionReader
{
    public Task<HelpdeskRequest?> FindAsync(Guid id, CancellationToken ct)
    {
        var organizationId = tenant.RequiredTenantId;
        return db.Set<HelpdeskRequest>().AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == id && row.TenantId == organizationId, ct);
    }
}

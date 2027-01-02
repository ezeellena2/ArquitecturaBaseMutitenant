using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk.Persistence.Readers;

/// <summary>Solo referencias centrales de Sistema. La lectura diaria toma lo pendiente por clave, sin traer diagnósticos.</summary>
internal sealed class HelpdeskIncidentAutomationReader(ApplicationDbContext db, ITenantContext tenant, TimeProvider clock)
{
    // Alcanza para recuperar una interrupción o una conexión caída varios días. Al habilitar la salida, lo viejo que nunca salió queda en la app.
    private static readonly TimeSpan NeverSentWindow = TimeSpan.FromDays(7);

    private IQueryable<HelpdeskIncident> Rows => db.Set<HelpdeskIncident>().AsNoTracking();

    internal Task<Guid?> FindAsync(HelpdeskFailureKey key, CancellationToken ct) =>
        tenant.TenantId != key.OrganizationId || key.OrganizationId == Guid.Empty
            ? Task.FromResult<Guid?>(null)
            : Rows.Where(x => x.OrganizationId == key.OrganizationId && x.Fingerprint == key.Fingerprint)
                .Select(x => (Guid?)x.Id).SingleOrDefaultAsync(ct);

    /// <summary>Nulo es Plataforma.</summary>
    internal Task<Guid?[]> OrganizationsAsync(CancellationToken ct) =>
        tenant.TenantId.HasValue ? Task.FromResult<Guid?[]>([])
            : Pending().Select(x => x.OrganizationId).Distinct().ToArrayAsync(ct);

    internal Task<HelpdeskIncidentTarget[]> PageAsync(Guid? organizationId, Guid after, int limit, CancellationToken ct) =>
        tenant.TenantId.HasValue ? Task.FromResult<HelpdeskIncidentTarget[]>([])
            : Pending().Where(x => x.OrganizationId == organizationId && x.Id.CompareTo(after) > 0)
                .OrderBy(x => x.Id).Take(limit)
                .Select(x => new HelpdeskIncidentTarget(x.OrganizationId, x.Id)).ToArrayAsync(ct);

    // Una falla vinculada vuelve acá solo si la búsqueda diaria informó un cambio o quedó algo a medio enviar.
    private IQueryable<HelpdeskIncident> Pending()
    {
        var since = clock.GetUtcNow().UtcDateTime - NeverSentWindow;
        return Rows.Where(x => x.UnverifiedSinceUtc != null || x.PendingMessageId != null
            || x.JiraId == null && (x.CreationStartedAtUtc != null || x.OccurredAtUtc >= since));
    }
}

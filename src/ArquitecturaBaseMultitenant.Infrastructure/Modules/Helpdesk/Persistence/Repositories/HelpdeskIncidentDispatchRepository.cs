using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk.Persistence.Repositories;

/// <summary>Una reserva de Sistema exige coincidencia exacta del ámbito, también para Plataforma.</summary>
internal sealed class HelpdeskIncidentDispatchRepository(ApplicationDbContext db, ITenantContext tenant,
    IHelpdeskIncidentProjectionRepository incidents) : IHelpdeskIncidentDispatchRepository
{
    public async Task<HelpdeskIncident?> LockAsync(HelpdeskIncidentTarget target, CancellationToken ct)
    {
        db.RequireTransaction();
        if (!target.IsValid || target.OrganizationId != tenant.TenantId) return null;
        var fingerprint = await db.Set<HelpdeskIncident>().AsNoTracking()
            .Where(x => x.OrganizationId == target.OrganizationId && x.Id == target.RequestId)
            .Select(x => x.Fingerprint).SingleOrDefaultAsync(ct);
        if (fingerprint is null) return null;
        var current = await incidents.LockAsync(new(target.OrganizationId, fingerprint), true, ct);
        return current?.Id == target.RequestId ? current : null;
    }

    public async Task<HelpdeskIncident[]> LockLinkedAsync(string[] jiraIds, CancellationToken ct)
    {
        db.RequireTransaction();
        // El número de Jira es único: una página trae a lo sumo una falla por número.
        var linked = db.Set<HelpdeskIncident>().Where(x => x.JiraId != null && jiraIds.Contains(x.JiraId));
        var keys = await linked.Select(x => new HelpdeskFailureKey(x.OrganizationId, x.Fingerprint)).ToArrayAsync(ct);
        if (keys.Length == 0) return [];
        await db.AcquireAdvisoryLocksInOneCallAsync(keys.Select(HelpdeskIncidentLocks.For), ct);
        return await linked.ToArrayAsync(ct);
    }

    public async Task<bool> CanLinkAsync(Guid id, string jiraId, CancellationToken ct)
    {
        db.RequireTransaction();
        if (string.IsNullOrWhiteSpace(jiraId)) return false;
        await db.AcquireAdvisoryLocksAsync([$"helpdesk:incident:link:{jiraId}"], ct);
        return !await db.Set<HelpdeskTicket>().AnyAsync(x => x.JiraId == jiraId, ct)
            && !await db.Set<HelpdeskIncident>().AnyAsync(x => x.JiraId == jiraId && x.Id != id, ct);
    }
}

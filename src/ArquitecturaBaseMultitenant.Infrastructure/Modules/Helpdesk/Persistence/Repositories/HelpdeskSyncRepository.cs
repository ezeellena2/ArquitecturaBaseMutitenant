using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk.Persistence.Repositories;

/// <summary>Reclama por vencimiento e identificador en la organización activa. El bloqueo dura solo el guardado.</summary>
internal sealed class HelpdeskSyncRepository(ApplicationDbContext db, ITenantContext tenant) : IHelpdeskSyncRepository
{
    public Task<HelpdeskTicketLink?> FindLinkedRequestAsync(string jiraId, CancellationToken ct) =>
        db.Set<HelpdeskTicket>().AsNoTracking().Where(ticket => ticket.JiraId == jiraId)
            .Select(ticket => new HelpdeskTicketLink(ticket.OrganizationId, ticket.Id)).SingleOrDefaultAsync(ct);

    public async Task<bool> HasLinksAsync(CancellationToken ct) =>
        await db.Set<HelpdeskTicket>().AnyAsync(ticket => ticket.JiraId != null && ticket.Status != HelpdeskRequestStatus.Deleted, ct)
        || await db.Set<HelpdeskIncident>().AnyAsync(incident => incident.JiraId != null, ct);

    public async Task<IReadOnlyList<HelpdeskLinkedTicket>> ListLinksAsync(string[] jiraIds, CancellationToken ct) =>
        await db.Set<HelpdeskTicket>().AsNoTracking().Where(ticket => ticket.JiraId != null && jiraIds.Contains(ticket.JiraId)
            && ticket.Status != HelpdeskRequestStatus.Deleted)
            .Select(ticket => new HelpdeskLinkedTicket(ticket.JiraId!, new HelpdeskTicketTarget(ticket.OrganizationId, ticket.Id),
                ticket.JiraUpdatedAtUtc))
            .Take(jiraIds.Length).ToListAsync(ct);

    public async Task<OrganizationTurnItem?> ClaimNextDueAsync(DateTime nowUtc, DateTime claimedUntilUtc, CancellationToken ct)
    {
        db.RequireTransaction();
        var tenantId = tenant.RequiredTenantId;
        DetachUnchanged();
        var rows = await db.Set<HelpdeskRequest>().FromSqlInterpolated($"""
            SELECT *, xmin FROM tenant."HelpdeskRequests"
            WHERE "TenantId" = {tenantId} AND "NextAttemptAtUtc" <= {nowUtc}
            ORDER BY "NextAttemptAtUtc", "Id"
            LIMIT 1 FOR NO KEY UPDATE SKIP LOCKED
            """).ToArrayAsync(ct);
        if (rows.SingleOrDefault() is not { } request) return null;
        request.ClaimSync(claimedUntilUtc);
        return new OrganizationTurnItem(request.Id, request.Attempts) { VersionAtUtc = request.NextAttemptAtUtc };
    }

    public Task<bool> OwnsClaimAsync(Guid requestId, DateTime claimedUntilUtc, CancellationToken ct) =>
        Current().AnyAsync(row => row.Id == requestId && row.NextAttemptAtUtc == claimedUntilUtc, ct);

    public Task<HelpdeskRequest?> LockAsync(Guid requestId, CancellationToken ct)
    {
        db.RequireTransaction();
        var tenantId = tenant.RequiredTenantId;
        DetachUnchanged();
        // La clave primaria (TenantId, Id) fija una única fila.
        return db.Set<HelpdeskRequest>().FromSqlInterpolated($"""
            SELECT *, xmin FROM tenant."HelpdeskRequests"
            WHERE "TenantId" = {tenantId} AND "Id" = {requestId}
            FOR NO KEY UPDATE
            """).SingleOrDefaultAsync(ct);
    }

    public Task<DateTime?> FindNextDueAtUtcAsync(CancellationToken ct) =>
        Current().Where(row => row.NextAttemptAtUtc != null).MinAsync(row => row.NextAttemptAtUtc, ct);

    public async Task<IReadOnlyList<Guid>> ListOrganizationsAsync(DateTime cutoffUtc, DateTime nowUtc,
        Guid after, int limit, CancellationToken ct) =>
        await db.Database.SqlQuery<Guid>($"""
            SELECT tenant.list_organizations_with_helpdesk_requests({cutoffUtc}, {nowUtc}, {after}, {limit}) AS "Value"
            """).ToListAsync(ct);

    private IQueryable<HelpdeskRequest> Current()
    {
        var tenantId = tenant.RequiredTenantId;
        return db.Set<HelpdeskRequest>().AsNoTracking().Where(row => row.TenantId == tenantId);
    }

    // Un mismo alcance procesa varios reclamos. El siguiente bloqueo tiene que leer lo que otra copia confirmó.
    private void DetachUnchanged()
    {
        foreach (var entry in db.ChangeTracker.Entries<HelpdeskRequest>().Where(e => e.State == EntityState.Unchanged).ToArray())
            entry.State = EntityState.Detached;
    }
}

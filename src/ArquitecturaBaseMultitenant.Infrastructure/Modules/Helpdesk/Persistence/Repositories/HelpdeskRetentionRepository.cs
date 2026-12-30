using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk.Persistence.Repositories;

/// <summary>Lectura por cursor y eliminación por lote en la organización actual, bajo los mismos bloqueos que la publicación.</summary>
internal sealed class HelpdeskRetentionRepository(ApplicationDbContext db, ITenantContext tenant) : IHelpdeskRetentionRepository
{
    public Task<Guid[]> OrganizationsAsync(HelpdeskRetentionWindow window, Guid after, int take, CancellationToken ct) =>
        db.Database.SqlQuery<Guid>($"""
            SELECT tenant.list_organizations_with_expired_helpdesk_requests(
                {window.InactiveBeforeUtc}, {window.ClosedBeforeUtc}, {window.Reconciled}, {after}, {take}) AS "Value"
            """).ToArrayAsync(ct);

    public Task<Guid[]> DueAsync(HelpdeskRetentionWindow window, Guid after, int take, CancellationToken ct)
    {
        var tenantId = tenant.RequiredTenantId;
        return db.Set<HelpdeskRequest>().AsNoTracking()
            .Where(row => row.TenantId == tenantId && row.Id.CompareTo(after) > 0
                && (row.LastChangedAtUtc <= window.InactiveBeforeUtc
                    || row.ClosedAtUtc <= window.ClosedBeforeUtc && row.RefreshPendingSinceUtc == null
                        && row.DeliveryState != HelpdeskDeliveryState.Stopped
                        && (window.Reconciled || row.JiraId == null)
                        && !db.Set<HelpdeskMessage>().Any(m => m.TenantId == tenantId && m.RequestId == row.Id
                            && (m.DeliveryState == HelpdeskDeliveryState.Pending || m.DeliveryState == HelpdeskDeliveryState.Uncertain))))
            .OrderBy(row => row.Id).Select(row => row.Id).Take(take).ToArrayAsync(ct);
    }

    public async Task<HelpdeskRequest[]> LockAsync(Guid[] ids, bool lockRequests, CancellationToken ct)
    {
        var tenantId = tenant.RequiredTenantId;
        await db.AcquireAdvisoryLocksInOneCallAsync(ids.Select(id => AdvisoryLockKeys.For(tenantId, "helpdesk-inbox", id)), ct);
        if (!lockRequests)
            return await db.Set<HelpdeskRequest>().AsNoTracking().Where(row => row.TenantId == tenantId && ids.Contains(row.Id))
                .ToArrayAsync(ct);

        return await db.Set<HelpdeskRequest>().FromSqlInterpolated($"""
            SELECT *, xmin FROM tenant."HelpdeskRequests"
            WHERE "TenantId" = {tenantId} AND "Id" = ANY({ids})
            ORDER BY "Id" FOR UPDATE
            """).AsNoTracking().ToArrayAsync(ct);
    }

    public Task<Guid[]> UnsettledAsync(Guid[] ids, CancellationToken ct)
    {
        var tenantId = tenant.RequiredTenantId;
        return db.Set<HelpdeskMessage>().AsNoTracking()
            .Where(m => m.TenantId == tenantId && ids.Contains(m.RequestId)
                && (m.DeliveryState == HelpdeskDeliveryState.Pending || m.DeliveryState == HelpdeskDeliveryState.Uncertain))
            .Select(m => m.RequestId).Distinct().ToArrayAsync(ct);
    }

    public async Task WithdrawAsync(Guid[] ids, CancellationToken ct)
    {
        db.RequireTransaction();
        var rows = await Tickets(ids).ToArrayAsync(ct);
        db.RemoveRange(rows);
    }

    public Task<Guid[]> PublishedAsync(Guid[] ids, CancellationToken ct) =>
        Tickets(ids).AsNoTracking().Select(row => row.Id).ToArrayAsync(ct);

    private IQueryable<HelpdeskTicket> Tickets(Guid[] ids)
    {
        var tenantId = tenant.RequiredTenantId;
        return db.Set<HelpdeskTicket>().Where(row => row.OrganizationId == tenantId && ids.Contains(row.Id));
    }

    public async Task<Guid[]> DeleteAsync(HelpdeskRequest[] rows, CancellationToken ct)
    {
        db.RequireTransaction();
        var tenantId = tenant.RequiredTenantId;
        if (rows.Length == 0) return [];
        if (rows.Any(row => row.TenantId != tenantId)) throw new InvalidOperationException("Wrong helpdesk retention scope.");
        var ids = rows.Select(row => row.Id).ToArray();
        var links = await db.Set<HelpdeskRequestFile>().Where(link => link.TenantId == tenantId && ids.Contains(link.RequestId))
            .ToArrayAsync(ct);
        var participants = await db.Set<HelpdeskParticipant>().Where(link => link.TenantId == tenantId && ids.Contains(link.RequestId))
            .ToArrayAsync(ct);
        db.RemoveRange(links);
        db.RemoveRange(participants);
        db.RemoveRange(rows);
        return links.Select(file => file.FileId).ToArray();
    }
}

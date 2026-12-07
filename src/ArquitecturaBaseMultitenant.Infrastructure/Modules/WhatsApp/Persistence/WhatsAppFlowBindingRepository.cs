using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Persistence;

internal sealed class WhatsAppFlowBindingRepository(
    ApplicationDbContext context,
    ITenantContext tenantContext) : IWhatsAppFlowBindingRepository
{
    public async Task<WhatsAppFlowBinding?> GetForUpdateAsync(Guid bindingId, CancellationToken ct)
    {
        var tenantId = RequireTenant();
        var row = await context.Set<WhatsAppFlowBinding>().FromSqlInterpolated($"""
            SELECT * FROM tenant."WhatsAppFlowBindings"
            WHERE "TenantId" = {tenantId} AND "Id" = {bindingId}
            FOR UPDATE
            """).SingleOrDefaultAsync(ct);
        if (row is not null && context.Entry(row).State == EntityState.Unchanged)
        {
            await context.Entry(row).ReloadAsync(ct);
        }

        return row;
    }

    public async Task<WhatsAppFlowBinding?> GetByVersionAndWabaForUpdateAsync(Guid versionId, string wabaId, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(wabaId);
        var tenantId = RequireTenant();
        var row = await context.Set<WhatsAppFlowBinding>().FromSqlInterpolated($"""
            SELECT * FROM tenant."WhatsAppFlowBindings"
            WHERE "TenantId" = {tenantId} AND "VersionId" = {versionId} AND "WabaId" = {wabaId}
            FOR UPDATE
            """).SingleOrDefaultAsync(ct);
        if (row is not null && context.Entry(row).State == EntityState.Unchanged)
        {
            await context.Entry(row).ReloadAsync(ct);
        }

        return row;
    }

    public async Task<IReadOnlyList<WhatsAppFlowBinding>> ListByPublicationForUpdateAsync(Guid publicationId, CancellationToken ct)
    {
        var tenantId = RequireTenant();
        var rows = await context.Set<WhatsAppFlowBinding>().FromSqlInterpolated($"""
            SELECT * FROM tenant."WhatsAppFlowBindings"
            WHERE "TenantId" = {tenantId} AND "PublicationId" = {publicationId}
            ORDER BY "Id"
            FOR UPDATE
            """).ToListAsync(ct);
        return await ReloadAsync(rows, ct);
    }

    public async Task<IReadOnlyList<WhatsAppFlowBinding>> ListForUpdateAsync(IReadOnlyCollection<Guid> bindingIds, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(bindingIds);
        var tenantId = RequireTenant();
        if (bindingIds.Count == 0) return [];
        var ids = bindingIds.Distinct().ToArray();
        var rows = await context.Set<WhatsAppFlowBinding>().FromSqlInterpolated($"""
            SELECT * FROM tenant."WhatsAppFlowBindings"
            WHERE "TenantId" = {tenantId} AND "Id" = ANY({ids})
            ORDER BY "Id"
            FOR UPDATE SKIP LOCKED
            """).ToListAsync(ct);
        return await ReloadAsync(rows, ct);
    }

    public async Task<IReadOnlyList<WhatsAppFlowBinding>> ListDeprecationDueForUpdateAsync(DateTime nowUtc, int limit, CancellationToken ct)
    {
        var tenantId = RequireTenant();
        if (limit <= 0) return [];
        // Repite las condiciones del índice parcial IX_WhatsAppFlowBindings_DeprecationDue para que lo use en lo publicado; el Flow de una
        // publicación que falló o se descartó después de pedir publicarlo (225) también se depreca, y va por el índice de la organización.
        var rows = await context.Set<WhatsAppFlowBinding>().FromSqlInterpolated($"""
            SELECT * FROM tenant."WhatsAppFlowBindings"
            WHERE "TenantId" = {tenantId}
              AND (("State" = 'Published' AND "DeprecatedAtUtc" IS NULL)
                OR ("State" = 'Failed' AND "Step" IN ('Publish', 'Verify') AND "MetaFlowId" IS NOT NULL))
              AND "DeprecationState" IN ('Pending', 'Uncertain')
              AND "DeprecationNextCheckAtUtc" <= {nowUtc}
            ORDER BY "DeprecationNextCheckAtUtc", "Id"
            LIMIT {limit}
            FOR UPDATE SKIP LOCKED
            """).ToListAsync(ct);
        return await ReloadAsync(rows, ct);
    }

    public void Add(WhatsAppFlowBinding binding)
    {
        ArgumentNullException.ThrowIfNull(binding);
        _ = RequireTenant();
        context.Set<WhatsAppFlowBinding>().Add(binding);
    }

    private async Task<IReadOnlyList<WhatsAppFlowBinding>> ReloadAsync(List<WhatsAppFlowBinding> rows, CancellationToken ct)
    {
        foreach (var row in rows)
        {
            if (context.Entry(row).State == EntityState.Unchanged)
            {
                await context.Entry(row).ReloadAsync(ct);
            }
        }

        return rows;
    }

    private Guid RequireTenant()
    {
        context.RequireTransaction();
        return tenantContext.RequiredTenantId;
    }
}

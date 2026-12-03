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
        foreach (var row in rows)
        {
            if (context.Entry(row).State == EntityState.Unchanged)
            {
                await context.Entry(row).ReloadAsync(ct);
            }
        }

        return rows;
    }

    public void Add(WhatsAppFlowBinding binding)
    {
        ArgumentNullException.ThrowIfNull(binding);
        _ = RequireTenant();
        context.Set<WhatsAppFlowBinding>().Add(binding);
    }

    private Guid RequireTenant()
    {
        context.RequireTransaction();
        return tenantContext.RequiredTenantId;
    }
}

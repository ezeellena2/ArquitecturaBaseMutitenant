using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Persistence;

internal sealed class WhatsAppAttentionRepository(ApplicationDbContext context, ITenantContext tenant) : IWhatsAppAttentionRepository
{
    public async Task<WhatsAppAttentionSettingsRow> ReadAsync(CancellationToken ct) =>
        WhatsAppAttentionSettingsRow.From(await ListAsync(ct));

    public async Task<IReadOnlyList<WhatsAppInboxAttention>> ListAsync(CancellationToken ct) =>
        await Settings().AsNoTracking().ToArrayAsync(ct);

    public Task<WhatsAppInboxAttention?> FindAsync(WhatsAppInbox inbox, CancellationToken ct) =>
        Settings().AsNoTracking().SingleOrDefaultAsync(row => row.Inbox == inbox, ct);

    public async Task<IReadOnlyList<WhatsAppInboxAttention>> ListForUpdateAsync(CancellationToken ct)
    {
        var tenantId = tenant.RequiredTenantId;
        await context.AcquireAdvisoryLocksAsync([AdvisoryLockKeys.For(tenantId, "whatsapp-attention", "settings")], ct);
        return await Settings().ToArrayAsync(ct);
    }

    public async Task ClearAuthorAsync(Guid userId, CancellationToken ct)
    {
        context.RequireTransaction();
        var tenantId = tenant.RequiredTenantId;
        // Conserva la política de la bandeja y el historial de modos al retirar el vínculo con la cuenta.
        await context.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE tenant."WhatsAppInboxAttention"
            SET "CreatedBy" = CASE WHEN "CreatedBy" = {userId} THEN NULL ELSE "CreatedBy" END,
                "ModifiedBy" = CASE WHEN "ModifiedBy" = {userId} THEN NULL ELSE "ModifiedBy" END
            WHERE "TenantId" = {tenantId} AND ("CreatedBy" = {userId} OR "ModifiedBy" = {userId})
            """, ct);
        await context.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE tenant."WhatsAppChatModeChanges" SET "ChangedByUserId" = NULL
            WHERE "TenantId" = {tenantId} AND "ChangedByUserId" = {userId}
            """, ct);
    }

    public void Add(WhatsAppInboxAttention settings)
    {
        context.RequireTransaction();
        _ = tenant.RequiredTenantId;
        context.Set<WhatsAppInboxAttention>().Add(settings);
    }

    private IQueryable<WhatsAppInboxAttention> Settings()
    {
        var tenantId = tenant.RequiredTenantId;
        return context.Set<WhatsAppInboxAttention>().Where(row => row.TenantId == tenantId);
    }
}

using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Persistence;

internal sealed class WhatsAppAssistantActionRepository(ApplicationDbContext db, ITenantContext tenant) : IWhatsAppAssistantActionRepository
{
    public void Add(WhatsAppAssistantAction action)
    {
        db.RequireTransaction();
        db.Add(action);
    }

    public Task<WhatsAppAssistantAction?> FindAsync(WhatsAppInbox inbox, Guid chatId, Guid actionId, CancellationToken ct)
    {
        var tenantId = tenant.RequiredTenantId;
        return db.Set<WhatsAppAssistantAction>().AsNoTracking().SingleOrDefaultAsync(action =>
            action.TenantId == tenantId && action.ChatId == chatId && action.Id == actionId &&
            db.Set<WhatsAppChat>().Any(chat => chat.TenantId == tenantId && chat.Id == action.ChatId && chat.Inbox == inbox), ct);
    }

    public async Task<WhatsAppAssistantAction?> GetDeliveryForUpdateAsync(Guid outboxMessageId, CancellationToken ct)
    {
        db.RequireTransaction();
        var rows = await db.Set<WhatsAppAssistantAction>().FromSqlInterpolated($"""
            SELECT * FROM tenant."WhatsAppAssistantActions"
            WHERE "TenantId" = {tenant.RequiredTenantId} AND "OutboxMessageId" = {outboxMessageId}
            FOR UPDATE
            """).ToListAsync(ct);
        return rows.SingleOrDefault();
    }

    public Task<bool> IsTerminalFailureAsync(Guid outboxMessageId, CancellationToken ct) =>
        db.OutboxMessages.AsNoTracking().AnyAsync(message => message.TenantId == tenant.RequiredTenantId && message.Id == outboxMessageId &&
            (message.Status == OutboxStatus.Uncertain || message.Status == OutboxStatus.Cancelled ||
                message.Status == OutboxStatus.Failed && message.NextAttemptAtUtc == null), ct);

    public async Task<WhatsAppAssistantAction?> GetForUpdateAsync(Guid chatId, Guid actionId, CancellationToken ct)
    {
        db.RequireTransaction();
        var rows = await db.Set<WhatsAppAssistantAction>().FromSqlInterpolated($"""
            SELECT * FROM tenant."WhatsAppAssistantActions"
            WHERE "TenantId" = {tenant.RequiredTenantId} AND "ChatId" = {chatId} AND "Id" = {actionId}
            FOR UPDATE
            """).ToListAsync(ct);
        return rows.SingleOrDefault();
    }
}

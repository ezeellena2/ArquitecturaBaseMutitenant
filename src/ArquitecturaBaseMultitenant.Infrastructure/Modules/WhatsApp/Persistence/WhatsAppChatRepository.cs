using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Persistence;

internal sealed class WhatsAppChatRepository(ApplicationDbContext context, ITenantContext tenant) : IWhatsAppChatRepository
{
    public Task LockAsync(Guid channelId, string waId, CancellationToken ct) =>
        context.AcquireAdvisoryLocksAsync([AdvisoryLockKeys.For(tenant.RequiredTenantId, "whatsapp-chat", channelId.ToString("N") + ":" + waId)], ct);

    public Task LockAssigneesAsync(IReadOnlyCollection<Guid> userIds, CancellationToken ct) =>
        context.AcquireAdvisoryLocksInOneCallAsync(userIds.Select(userId =>
            AdvisoryLockKeys.For(tenant.RequiredTenantId, "whatsapp-assignee", userId)), ct);

    public Task<WhatsAppChat?> GetAsync(Guid channelId, string waId, WhatsAppInbox inbox, CancellationToken ct)
    {
        context.RequireTransaction();
        var tenantId = tenant.RequiredTenantId;
        return context.Set<WhatsAppChat>().SingleOrDefaultAsync(value => value.TenantId == tenantId && value.ChannelId == channelId
            && value.WaId == waId && value.Inbox == inbox, ct);
    }

    public async Task<WhatsAppChat?> GetForUpdateAsync(Guid id, WhatsAppInbox inbox, uint? expectedVersion, CancellationToken ct)
    {
        context.RequireTransaction();
        var tenantId = tenant.RequiredTenantId;
        return await WhatsAppChatForUpdate.SingleAsync(context, context.Set<WhatsAppChat>().FromSqlInterpolated($"""
            SELECT *, xmin FROM tenant."WhatsAppChats" WHERE "TenantId" = {tenantId} AND "Id" = {id} AND "Inbox" = {inbox.ToString()} FOR UPDATE
            """), expectedVersion, ct);
    }

    public async Task<WhatsAppChat?> GetByIdForUpdateAsync(Guid id, CancellationToken ct)
    {
        context.RequireTransaction();
        var tenantId = tenant.RequiredTenantId;
        return await WhatsAppChatForUpdate.SingleAsync(context, context.Set<WhatsAppChat>().FromSqlInterpolated($"""
            SELECT *, xmin FROM tenant."WhatsAppChats" WHERE "TenantId" = {tenantId} AND "Id" = {id} FOR UPDATE
            """), expectedVersion: null, ct);
    }

    public Task<WhatsAppChat?> FindForAssistantTurnAsync(Guid chatId, CancellationToken ct)
    {
        var tenantId = tenant.RequiredTenantId;
        return context.Set<WhatsAppChat>().AsNoTracking().SingleOrDefaultAsync(chat => chat.TenantId == tenantId && chat.Id == chatId, ct);
    }

    public Task<bool> HasInboundAsync(string wamid, CancellationToken ct)
    {
        var tenantId = tenant.RequiredTenantId;
        return context.Set<WhatsAppChatMessage>().AnyAsync(value => value.TenantId == tenantId && value.Wamid == wamid, ct);
    }

    public Task<WhatsAppChatMessage?> GetByWamidAsync(string wamid, CancellationToken ct)
    {
        context.RequireTransaction();
        var tenantId = tenant.RequiredTenantId;
        return context.Set<WhatsAppChatMessage>().SingleOrDefaultAsync(value => value.TenantId == tenantId && value.Wamid == wamid, ct);
    }

    public Task<bool> HasAvailableAssistantMenuAsync(Guid outboxId, DateTime nowUtc, CancellationToken ct)
    {
        var tenantId = tenant.RequiredTenantId;
        var oldestUtc = nowUtc - WhatsAppChatBase.Window;
        return context.OutboxMessages.AsNoTracking().AnyAsync(message =>
            message.Id == outboxId && message.TenantId == tenantId && message.Channel == "whatsapp" &&
            (message.Status == OutboxStatus.Sent && message.CreatedAtUtc > oldestUtc ||
             message.Status == OutboxStatus.Pending && message.DiscardAfterUtc > nowUtc), ct);
    }

    public Task<bool> HasOperatorTemplateSinceAsync(Guid chatId, DateTime sinceUtc, CancellationToken ct)
    {
        context.RequireTransaction();
        var tenantId = tenant.RequiredTenantId;
        return context.Set<WhatsAppChatMessage>().AsNoTracking().AnyAsync(value => value.TenantId == tenantId
            && value.ChatId == chatId && value.Direction == WhatsAppMessageDirection.Outbound
            && value.Kind == WhatsAppChatMessageKind.Template && value.AuthorUserId != null
            && value.Status != WhatsAppChatMessageStatus.Failed && value.CreatedAtUtc > sinceUtc, ct);
    }

    public Task<bool> HasPhoneEchoSinceAsync(Guid chatId, DateTime sinceUtc, CancellationToken ct)
    {
        context.RequireTransaction();
        var tenantId = tenant.RequiredTenantId;
        return context.Set<WhatsAppChatMessage>().AsNoTracking().AnyAsync(value => value.TenantId == tenantId
            && value.ChatId == chatId && value.SentFromPhone && value.CreatedAtUtc >= sinceUtc, ct);
    }

    public Task<WhatsAppChatMessage?> GetOutboundAsync(Guid outboxMessageId, CancellationToken ct)
    {
        context.RequireTransaction();
        return Outbound(outboxMessageId).SingleOrDefaultAsync(ct);
    }

    public Task<WhatsAppChatMessage?> GetLastInboundAsync(Guid chatId, CancellationToken ct)
    {
        context.RequireTransaction();
        var tenantId = tenant.RequiredTenantId;
        return context.Set<WhatsAppChatMessage>().AsNoTracking()
            .Where(message => message.TenantId == tenantId && message.ChatId == chatId && message.Direction == WhatsAppMessageDirection.Inbound)
            .OrderByDescending(message => message.CreatedAtUtc).ThenByDescending(message => message.Id).FirstOrDefaultAsync(ct);
    }

    public Task<WhatsAppChatMessage?> GetAudioForCaptionAsync(Guid outboxMessageId, CancellationToken ct)
    {
        context.RequireTransaction();
        return WhatsAppChatForUpdate.MessageByAuthorAsync(Outbound(outboxMessageId),
            (author, token) => LockAssigneesAsync([author], token), ct);
    }

    private IQueryable<WhatsAppChatMessage> Outbound(Guid outboxMessageId)
    {
        var tenantId = tenant.RequiredTenantId;
        return context.Set<WhatsAppChatMessage>().Where(message => message.TenantId == tenantId && message.OutboxMessageId == outboxMessageId);
    }

    public async Task<IReadOnlyList<WhatsAppChatMessage>> ListOutboundByOutboxIdsAsync(IReadOnlyCollection<Guid> outboxMessageIds,
        CancellationToken ct)
    {
        context.RequireTransaction();
        if (outboxMessageIds.Count == 0) return [];
        var tenantId = tenant.RequiredTenantId;
        var ids = outboxMessageIds.ToArray();
        return await context.Set<WhatsAppChatMessage>()
            .Where(value => value.TenantId == tenantId && value.OutboxMessageId != null && ids.Contains(value.OutboxMessageId.Value))
            .ToArrayAsync(ct);
    }

    public async Task<IReadOnlyList<WhatsAppChat>> ListTakenByAsync(IReadOnlyCollection<Guid> userIds, CancellationToken ct)
    {
        context.RequireTransaction();
        if (userIds.Count == 0) return [];
        var tenantId = tenant.RequiredTenantId;
        Guid?[] assignees = [.. userIds.Select(userId => (Guid?)userId)];
        return await context.Set<WhatsAppChat>().Where(value => value.TenantId == tenantId && assignees.Contains(value.AssigneeUserId))
            .ToArrayAsync(ct);
    }

    public async Task<IReadOnlyList<WhatsAppChatMessage>> ListAuthoredByAsync(Guid userId, CancellationToken ct)
    {
        context.RequireTransaction();
        var tenantId = tenant.RequiredTenantId;
        return await context.Set<WhatsAppChatMessage>().Where(value => value.TenantId == tenantId
            && (value.AuthorUserId == userId || value.ReviewedByUserId == userId)).ToArrayAsync(ct);
    }

    public async Task<IReadOnlyList<WhatsAppChat>> ListByTeamAsync(Guid teamId, CancellationToken ct)
    {
        context.RequireTransaction();
        var tenantId = tenant.RequiredTenantId;
        return await context.Set<WhatsAppChat>().Where(value => value.TenantId == tenantId && value.TeamId == teamId).ToArrayAsync(ct);
    }

    public async Task ClearReceivedLocationsAsync(Guid userId, CancellationToken ct)
    {
        context.RequireTransaction();
        var tenantId = tenant.RequiredTenantId;
        var chats = context.Set<WhatsAppChat>().Where(chat => chat.TenantId == tenantId && chat.MemberUserId == userId);
        await context.Set<WhatsAppChatMessage>()
            .Where(message => message.TenantId == tenantId && (message.LocationAccountId == userId
                || (message.Kind == WhatsAppChatMessageKind.Location && message.LocationAccountId == null && message.Text != null
                    && chats.Any(chat => chat.Id == message.ChatId))))
            .ExecuteUpdateAsync(update => update.SetProperty(message => message.Text, (string?)null)
                .SetProperty(message => message.FormNoticeName, (string?)null)
                .SetProperty(message => message.SharedContactData, (string?)null)
                .SetProperty(message => message.LocationAccountId, (Guid?)null), ct);
    }

    public Task<WhatsAppChatMessage?> GetMessageAsync(Guid chatId, Guid messageId, CancellationToken ct)
    {
        context.RequireTransaction();
        var tenantId = tenant.RequiredTenantId;
        return context.Set<WhatsAppChatMessage>().SingleOrDefaultAsync(value => value.TenantId == tenantId && value.ChatId == chatId
            && value.Id == messageId, ct);
    }

    public async Task<WhatsAppChatMessage?> GetMessageForUpdateAsync(Guid chatId, Guid messageId, CancellationToken ct)
    {
        context.RequireTransaction();
        var tenantId = tenant.RequiredTenantId;
        var rows = await context.Set<WhatsAppChatMessage>().FromSqlInterpolated($"""
            SELECT * FROM tenant."WhatsAppChatMessages"
            WHERE "TenantId" = {tenantId} AND "ChatId" = {chatId} AND "Id" = {messageId}
            FOR UPDATE
            """).ToArrayAsync(ct);
        return rows.SingleOrDefault();
    }

    public void Add(WhatsAppChat chat) { context.RequireTransaction(); _ = tenant.RequiredTenantId; context.Set<WhatsAppChat>().Add(chat); }
    public void Add(WhatsAppChatModeChange change) { context.RequireTransaction(); _ = tenant.RequiredTenantId; context.Set<WhatsAppChatModeChange>().Add(change); }
    public void Add(WhatsAppChatMessage message) { context.RequireTransaction(); _ = tenant.RequiredTenantId; context.Set<WhatsAppChatMessage>().Add(message); }
}

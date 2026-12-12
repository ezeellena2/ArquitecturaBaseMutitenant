using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Persistence;

internal sealed class WhatsAppFormActionReader(ApplicationDbContext db, ITenantContext tenant) : IWhatsAppFormActionReader
{
    public Task<WhatsAppFormActionChatRow?> FindChatAsync(StructuredRecipient recipient, CancellationToken ct)
    {
        var organization = tenant.RequiredTenantId;
        var chats = CurrentChats().Where(chat => chat.LastInboundAtUtc != null);
        chats = recipient.UserId is { } user
            ? chats.Where(chat => chat.Inbox == WhatsAppInbox.Internal && chat.MemberUserId == user)
            : chats.Where(chat => chat.Inbox == WhatsAppInbox.Customers && chat.CustomerId == recipient.ContactId);
        return ProjectChats(chats.Where(chat => db.Set<WhatsAppChannel>().Any(channel => channel.Id == chat.ChannelId
                && channel.OrganizationId == organization && channel.Status != WhatsAppNumberStatus.Disconnected))
            .OrderByDescending(chat => chat.LastInboundAtUtc).ThenBy(chat => chat.Id)).FirstOrDefaultAsync(ct);
    }

    public Task<WhatsAppFormActionChatRow?> FindChatAsync(Guid chatId, CancellationToken ct) =>
        ProjectChats(CurrentChats().Where(chat => chat.Id == chatId)).SingleOrDefaultAsync(ct);

    public Task<Guid?> FindOutboxAsync(Guid noticeId, CancellationToken ct) =>
        Notices().Where(message => message.FormActionNoticeId == noticeId).Select(message => message.OutboxMessageId).SingleOrDefaultAsync(ct);

    public Task<WhatsAppFormActionNoticeRow?> FindNoticeForCopyAsync(Guid messageId, CancellationToken ct) =>
        Notices().Where(message => message.Id == messageId && message.LocationAccountId == null)
            .Select(message => new WhatsAppFormActionNoticeRow(message.Id, message.ChatId, message.Text, message.MediaKind,
                message.CreatedAtUtc)).SingleOrDefaultAsync(ct);

    public async Task<IReadOnlyList<WhatsAppFormActionStateRow>> ListStatesAsync(IReadOnlyCollection<Guid> outboxIds, CancellationToken ct)
    {
        if (outboxIds.Count == 0) return [];
        var ids = outboxIds.ToArray();
        var organization = tenant.RequiredTenantId;
        var rows = await (from message in Notices()
                          where message.OutboxMessageId != null && ids.Contains(message.OutboxMessageId.Value)
                          from outbox in db.OutboxMessages.AsNoTracking().Where(item => item.Id == message.OutboxMessageId
                              && item.TenantId == organization).DefaultIfEmpty()
                          select new
                          {
                              message.OutboxMessageId,
                              message.Status,
                              message.FailureReason,
                              message.ReviewedByUserId,
                              message.ReviewedAtUtc,
                              OutboxStatus = (OutboxStatus?)outbox.Status,
                              outbox.NextAttemptAtUtc,
                              outbox.LastErrorCode
                          })
            .ToArrayAsync(ct);

        return [.. rows.Select(row => new WhatsAppFormActionStateRow(row.OutboxMessageId!.Value, State(row.Status, row.OutboxStatus, row.NextAttemptAtUtc),
            row.FailureReason ?? row.LastErrorCode, row.ReviewedByUserId, row.ReviewedAtUtc))];
    }

    public Task<bool> HasLinkedCopyAsync(Guid linkId, Guid messageId, CancellationToken ct) => db.Set<WhatsAppLinkedMessage>()
        .AnyAsync(row => row.BusinessTenantId == tenant.RequiredTenantId && row.LinkId == linkId && row.Id == messageId, ct);

    private IQueryable<WhatsAppChat> CurrentChats()
    {
        var organization = tenant.RequiredTenantId;
        return db.Set<WhatsAppChat>().AsNoTracking().Where(chat => chat.TenantId == organization
            && (chat.Inbox == WhatsAppInbox.Internal || db.Set<WhatsAppCustomer>().Any(customer => customer.TenantId == organization
                && customer.Id == chat.CustomerId && customer.WaId == chat.WaId)));
    }

    private IQueryable<WhatsAppChatMessage> Notices() => db.Set<WhatsAppChatMessage>().AsNoTracking()
        .Where(message => message.TenantId == tenant.RequiredTenantId && message.FormActionNoticeId != null);

    private static IQueryable<WhatsAppFormActionChatRow> ProjectChats(IQueryable<WhatsAppChat> chats) =>
        chats.Select(chat => new WhatsAppFormActionChatRow(chat.Id, chat.ChannelId, chat.WaId, chat.Inbox, chat.CustomerId,
            chat.MemberUserId, chat.LastInboundAtUtc));

    private static StructuredActionDeliveryState State(WhatsAppChatMessageStatus chat, OutboxStatus? outbox, DateTime? nextAttemptAtUtc) => (chat, outbox) switch
    {
        (WhatsAppChatMessageStatus.Failed, _) or (_, OutboxStatus.Cancelled) => StructuredActionDeliveryState.Failed,
        (_, OutboxStatus.Failed) when nextAttemptAtUtc is null => StructuredActionDeliveryState.Failed,
        (WhatsAppChatMessageStatus.Uncertain, _) or (_, OutboxStatus.Uncertain) => StructuredActionDeliveryState.Unconfirmed,
        (WhatsAppChatMessageStatus.Read, _) => StructuredActionDeliveryState.Read,
        (WhatsAppChatMessageStatus.Delivered, _) => StructuredActionDeliveryState.Delivered,
        (WhatsAppChatMessageStatus.Sent, _) or (_, OutboxStatus.Sent) => StructuredActionDeliveryState.Sent,
        _ => StructuredActionDeliveryState.Pending,
    };
}

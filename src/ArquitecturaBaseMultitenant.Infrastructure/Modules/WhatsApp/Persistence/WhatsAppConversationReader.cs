using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Persistence;

/// <summary>
/// Las bandejas de la organización del claim (con RLS) y las consultas de Plataforma. El estado de lo que salió se lee del
/// outbox (pendiente, fallido con su código o «Sin confirmar», ADR 0066) y de la fila «accepted» de Meta (enviado, entregado,
/// leído o fallido), que manda sobre la cola.
/// </summary>
internal sealed class WhatsAppConversationReader(ApplicationDbContext context, ITenantContext tenant) : IWhatsAppConversationReader
{
    public async Task<PagedResult<WhatsAppConversationRow>> ListAsync(WhatsAppInbox? inbox, WhatsAppConversationListRequest request, Guid userId,
        CancellationToken ct)
    {
        var rows = Rows(inbox);
        if (request.TeamId is { } teamId) rows = rows.Where(row => row.TeamId == teamId);
        rows = request.State switch
        {
            WhatsAppConversationFilter.Untaken => rows.Where(row => row.AssigneeUserId == null),
            WhatsAppConversationFilter.Mine => rows.Where(row => row.AssigneeUserId == userId),
            _ => rows,
        };
        var page = await rows.ApplySearch(request.Search, row => row.ContactName, row => row.WaId)
            .OrderByDescending(row => row.LastMessageAtUtc).ThenByDescending(row => row.Id).ToPagedResultAsync(request, ct);
        return page.Map(Row);
    }

    public async Task<WhatsAppConversationRow?> FindAsync(WhatsAppInbox? inbox, Guid id, CancellationToken ct) =>
        await Rows(inbox).Where(row => row.Id == id).SingleOrDefaultAsync(ct) is { } row ? Row(row) : null;

    public Task<int> CountAsync(WhatsAppInbox? inbox, bool untaken, CancellationToken ct)
    {
        if (inbox is not { } value)
            return untaken
                ? context.Set<PlatformWhatsAppChat>().CountAsync(chat => chat.AssigneeUserId == null, ct)
                : context.Set<PlatformWhatsAppChat>().CountAsync(ct);
        var tenantId = tenant.RequiredTenantId;
        return untaken
            ? context.Set<WhatsAppChat>().CountAsync(
                chat => chat.TenantId == tenantId && chat.Inbox == value && chat.AssigneeUserId == null, ct)
            : context.Set<WhatsAppChat>().CountAsync(
                chat => chat.TenantId == tenantId && chat.Inbox == value, ct);
    }

    public async Task<PagedResult<WhatsAppChatMessageResponse>> ListMessagesAsync(WhatsAppInbox? inbox, Guid chatId, PagedRequest request,
        CancellationToken ct)
    {
        var page = await (inbox is null ? Project(PlatformMessages(chatId)) : Project(OrganizationMessages(chatId))).ToPagedResultAsync(request, ct);
        return page.Map(Message);
    }

    public async Task<WhatsAppChatMessageResponse?> FindMessageAsync(WhatsAppInbox? inbox, Guid chatId, Guid messageId, CancellationToken ct)
    {
        var rows = inbox is null ? Project(PlatformMessages(chatId).Where(message => message.Id == messageId))
            : Project(OrganizationMessages(chatId).Where(message => message.Id == messageId));
        return await rows.SingleOrDefaultAsync(ct) is { } row ? Message(row) : null;
    }

    private IQueryable<PlatformWhatsAppChatMessage> PlatformMessages(Guid chatId) =>
        context.Set<PlatformWhatsAppChatMessage>().AsNoTracking().Where(message => message.ChatId == chatId);

    private IQueryable<WhatsAppChatMessage> OrganizationMessages(Guid chatId)
    {
        var tenantId = tenant.RequiredTenantId;
        return context.Set<WhatsAppChatMessage>().AsNoTracking().Where(message => message.TenantId == tenantId && message.ChatId == chatId);
    }

    public async Task<IReadOnlyDictionary<Guid, int>> ListTakenCountsAsync(WhatsAppInbox? inbox, IReadOnlyCollection<Guid> userIds, CancellationToken ct)
    {
        if (userIds.Count == 0) return new Dictionary<Guid, int>();
        if (inbox is not { } value)
            return await context.Set<PlatformWhatsAppChat>().AsNoTracking()
                .Where(chat => chat.AssigneeUserId != null && userIds.Contains(chat.AssigneeUserId.Value))
                .GroupBy(chat => chat.AssigneeUserId!.Value).Select(group => new { group.Key, Count = group.Count() })
                .ToDictionaryAsync(group => group.Key, group => group.Count, ct);
        var tenantId = tenant.RequiredTenantId;
        return await context.Set<WhatsAppChat>().AsNoTracking()
            .Where(chat => chat.TenantId == tenantId && chat.Inbox == value && chat.AssigneeUserId != null
                && userIds.Contains(chat.AssigneeUserId.Value))
            .GroupBy(chat => chat.AssigneeUserId!.Value).Select(group => new { group.Key, Count = group.Count() })
            .ToDictionaryAsync(group => group.Key, group => group.Count, ct);
    }

    public async Task<IReadOnlyList<WhatsAppWaitingRow>> ListWaitingAsync(bool platform, CancellationToken ct)
    {
        if (platform)
            return await context.Set<PlatformWhatsAppChat>().AsNoTracking()
                .Where(chat => chat.TeamId != null && chat.AssigneeUserId == null && chat.WaitingSinceUtc != null)
                .GroupBy(chat => chat.TeamId!.Value)
                .Select(group => new WhatsAppWaitingRow(group.Key, group.Count(), group.Min(chat => chat.WaitingSinceUtc!.Value))).ToArrayAsync(ct);
        var tenantId = tenant.RequiredTenantId;
        return await context.Set<WhatsAppChat>().AsNoTracking()
            .Where(chat => chat.TenantId == tenantId && chat.TeamId != null && chat.AssigneeUserId == null && chat.WaitingSinceUtc != null)
            .GroupBy(chat => chat.TeamId!.Value)
            .Select(group => new WhatsAppWaitingRow(group.Key, group.Count(), group.Min(chat => chat.WaitingSinceUtc!.Value))).ToArrayAsync(ct);
    }

    private IQueryable<ConversationProjection> Rows(WhatsAppInbox? inbox)
    {
        var channels = context.Set<WhatsAppChannel>().AsNoTracking();
        if (inbox is null)
            return from chat in context.Set<PlatformWhatsAppChat>().AsNoTracking()
                   join channel in channels on chat.ChannelId equals channel.Id
                   from team in context.Set<PlatformWhatsAppTeam>().AsNoTracking().Where(team => team.Id == chat.TeamId).DefaultIfEmpty()
                   select new ConversationProjection
                   {
                       Id = chat.Id,
                       Inbox = null,
                       ContactId = null,
                       ContactName = null,
                       Tags = null,
                       MemberUserId = null,
                       WaId = chat.WaId,
                       LastMessagePreview = chat.LastMessagePreview,
                       LastMessageAtUtc = chat.LastMessageAtUtc,
                       AwaitingReply = chat.AwaitingReply,
                       TeamId = chat.TeamId,
                       TeamName = team == null ? null : team.Name,
                       AssigneeUserId = chat.AssigneeUserId,
                       AssigneeMemberId = null,
                       LastInboundAtUtc = chat.LastInboundAtUtc,
                       ChannelId = channel.Id,
                       Linked = false,
                       ChannelNumber = channel.DisplayNumber,
                       ChannelStatus = channel.Status,
                       ChannelRestrictedUntilUtc = channel.RestrictedUntilUtc,
                       ChannelIsPermanentlyRestricted = channel.IsPermanentlyRestricted,
                       Version = chat.Version,
                       ChannelWabaId = channel.WabaId,
                   };
        var tenantId = tenant.RequiredTenantId;
        var box = inbox.Value;
        return from chat in context.Set<WhatsAppChat>().AsNoTracking().Where(chat => chat.TenantId == tenantId && chat.Inbox == box)
               join channel in channels on chat.ChannelId equals channel.Id
               from customer in context.Set<WhatsAppCustomer>().AsNoTracking()
                   .Where(customer => customer.TenantId == tenantId && customer.Id == chat.CustomerId).DefaultIfEmpty()
               from team in context.Set<WhatsAppTeam>().AsNoTracking()
                   .Where(team => team.TenantId == tenantId && team.Id == chat.TeamId).DefaultIfEmpty()
               from member in context.Members.AsNoTracking()
                   .Where(member => member.TenantId == tenantId && member.UserId == chat.AssigneeUserId && member.Status == MemberStatus.Active)
                   .DefaultIfEmpty()
               select new ConversationProjection
               {
                   Id = chat.Id,
                   Inbox = chat.Inbox,
                   ContactId = chat.CustomerId,
                   ContactName = customer == null ? null : customer.Name,
                   Tags = customer == null ? null : customer.Tags,
                   MemberUserId = chat.MemberUserId,
                   WaId = chat.WaId,
                   LastMessagePreview = chat.LastMessagePreview,
                   LastMessageAtUtc = chat.LastMessageAtUtc,
                   AwaitingReply = chat.AwaitingReply,
                   TeamId = chat.TeamId,
                   TeamName = team == null ? null : team.Name,
                   AssigneeUserId = chat.AssigneeUserId,
                   AssigneeMemberId = member == null ? null : member.Id,
                   LastInboundAtUtc = chat.LastInboundAtUtc,
                   ChannelId = channel.Id,
                   Linked = context.Set<WhatsAppConversationLink>().Any(link => link.ChatId == chat.Id),
                   ChannelNumber = channel.DisplayNumber,
                   ChannelStatus = channel.Status,
                   ChannelRestrictedUntilUtc = channel.RestrictedUntilUtc,
                   ChannelIsPermanentlyRestricted = channel.IsPermanentlyRestricted,
                   Version = chat.Version,
                   ChannelWabaId = channel.WabaId,
                   ContactConsent = customer == null ? null : customer.Consent,
               };
    }

    private static WhatsAppConversationRow Row(ConversationProjection row) => new(row.Id, row.Inbox, row.ContactId, row.ContactName,
        row.Tags is null ? [] : [.. row.Tags], row.MemberUserId, row.WaId, row.LastMessagePreview, row.LastMessageAtUtc, row.AwaitingReply,
        row.TeamId, row.TeamName, row.AssigneeUserId, row.AssigneeMemberId, row.LastInboundAtUtc, row.ChannelId, row.ChannelNumber,
        row.ChannelStatus, row.Version, row.Linked, row.ContactConsent, row.ChannelWabaId,
        row.ChannelRestrictedUntilUtc, row.ChannelIsPermanentlyRestricted);

    private IQueryable<MessageProjection> Project<T>(IQueryable<T> messages) where T : WhatsAppChatMessageBase =>
            from message in messages
            from outbox in context.OutboxMessages.AsNoTracking().Where(outbox => outbox.Id == message.OutboxMessageId).DefaultIfEmpty()
            from accepted in context.Set<WhatsAppMessage>().AsNoTracking()
                .Where(accepted => message.OutboxMessageId != null && accepted.EventType == "accepted" && accepted.OutboxMessageId == message.OutboxMessageId)
                .DefaultIfEmpty()
            orderby message.CreatedAtUtc descending, message.Id descending
            select new MessageProjection
            {
                Id = message.Id,
                Kind = message.Kind,
                Direction = message.Direction,
                Author = message.AuthorName,
                Text = message.Text,
                MediaKind = message.MediaKind,
                Status = message.Status,
                FailureReason = message.FailureReason,
                CreatedAtUtc = message.CreatedAtUtc,
                OutboxStatus = outbox == null ? null : outbox.Status,
                OutboxError = outbox == null ? null : outbox.LastErrorCode,
                Delivery = accepted == null ? null : accepted.Status,
                ReviewedByName = message.ReviewedByName,
                ReviewedAtUtc = message.ReviewedAtUtc,
                SentFromPhone = message.SentFromPhone,
            };

    /// <summary>
    /// Lo que salió toma el estado más avanzado que se conoce; un rechazo del outbox lleva su código seguro. Si la cola dejó
    /// «Sin confirmar» sin <c>wamid</c> (sin fila <c>accepted</c>), ningún webhook posterior lo empareja y pide revisión manual
    /// (ADR 0066); solo si existe fila <c>accepted</c>, el estado informado por Meta manda.
    /// </summary>
    private static WhatsAppChatMessageResponse Message(MessageProjection row)
    {
        var (status, reason) = row.Direction == WhatsAppMessageDirection.Inbound || row.Kind == WhatsAppChatMessageKind.Note
            ? (row.Status, row.FailureReason)
            : ResolveOutboundStatus(row);
        return new(row.Id, row.Kind, row.Direction, row.Author, row.Text, row.MediaKind, status, reason, row.CreatedAtUtc)
        {
            ReviewedByName = row.ReviewedByName,
            ReviewedAtUtc = row.ReviewedAtUtc,
            SentFromPhone = row.SentFromPhone,
        };
    }

    private static (WhatsAppChatMessageStatus Status, string? Reason) ResolveOutboundStatus(MessageProjection row)
    {
        if (row.Status == WhatsAppChatMessageStatus.Read || row.Delivery == WhatsAppMessageStatus.Read)
            return (WhatsAppChatMessageStatus.Read, null);
        if (row.Status == WhatsAppChatMessageStatus.Delivered || row.Delivery == WhatsAppMessageStatus.Delivered)
            return (WhatsAppChatMessageStatus.Delivered, null);
        if (row.Status == WhatsAppChatMessageStatus.Failed)
            return (WhatsAppChatMessageStatus.Failed, row.FailureReason);
        if (row.Delivery == WhatsAppMessageStatus.Failed)
            return (WhatsAppChatMessageStatus.Failed, row.FailureReason);
        if (row.OutboxStatus is OutboxStatus.Failed or OutboxStatus.Cancelled)
            return (WhatsAppChatMessageStatus.Failed, row.OutboxError);
        if (row.Status == WhatsAppChatMessageStatus.Sent || row.Delivery is not null || row.OutboxStatus == OutboxStatus.Sent)
            return (WhatsAppChatMessageStatus.Sent, null);
        if (row.Status == WhatsAppChatMessageStatus.Uncertain || row.OutboxStatus == OutboxStatus.Uncertain)
            return (WhatsAppChatMessageStatus.Uncertain, null);
        return (row.Status, row.FailureReason);
    }

    private sealed class ConversationProjection
    {
        public Guid Id { get; init; }
        public WhatsAppInbox? Inbox { get; init; }
        public Guid? ContactId { get; init; }
        public string? ContactName { get; init; }
        public IReadOnlyCollection<string>? Tags { get; init; }
        public Guid? MemberUserId { get; init; }
        public string WaId { get; init; } = string.Empty;
        public string? LastMessagePreview { get; init; }
        public DateTime LastMessageAtUtc { get; init; }
        public bool AwaitingReply { get; init; }
        public Guid? TeamId { get; init; }
        public string? TeamName { get; init; }
        public Guid? AssigneeUserId { get; init; }
        public Guid? AssigneeMemberId { get; init; }
        public DateTime? LastInboundAtUtc { get; init; }
        public Guid ChannelId { get; init; }
        public string? ChannelNumber { get; init; }
        public WhatsAppNumberStatus ChannelStatus { get; init; }
        public DateTime? ChannelRestrictedUntilUtc { get; init; }
        public bool ChannelIsPermanentlyRestricted { get; init; }
        public uint Version { get; init; }
        public bool Linked { get; init; }
        public WhatsAppConsent? ContactConsent { get; init; }
        public string? ChannelWabaId { get; init; }
    }

    private sealed class MessageProjection
    {
        public Guid Id { get; init; }
        public WhatsAppChatMessageKind Kind { get; init; }
        public WhatsAppMessageDirection Direction { get; init; }
        public string? Author { get; init; }
        public string? Text { get; init; }
        public WhatsAppMediaKind? MediaKind { get; init; }
        public WhatsAppChatMessageStatus Status { get; init; }
        public string? FailureReason { get; init; }
        public DateTime CreatedAtUtc { get; init; }
        public OutboxStatus? OutboxStatus { get; init; }
        public string? OutboxError { get; init; }
        public WhatsAppMessageStatus? Delivery { get; init; }
        public string? ReviewedByName { get; init; }
        public DateTime? ReviewedAtUtc { get; init; }
        public bool SentFromPhone { get; init; }
    }
}

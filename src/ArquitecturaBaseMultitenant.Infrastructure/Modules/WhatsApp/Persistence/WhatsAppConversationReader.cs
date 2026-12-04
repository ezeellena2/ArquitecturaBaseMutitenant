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
/// Las bandejas de la organización del claim (con RLS) y las consultas de Plataforma. El estado de lo que salió combina el
/// outbox (pendiente, enviado, fallido con su código o «Sin confirmar», ADR 0066) con fallos de entrega posteriores guardados
/// directamente en la fila del mensaje, y deriva los estados de formularios al leer (E14, B10 y 240).
/// </summary>
internal sealed class WhatsAppConversationReader(ApplicationDbContext context, ITenantContext tenant, TimeProvider clock)
    : IWhatsAppConversationReader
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
        var lastForms = inbox is null
            ? new Dictionary<Guid, WhatsAppConversationLastFormResponse>()
            : await ResolveLastFormsAsync(page.Items, ct);
        return page.Map(row => Row(row, row.LastFormMessageId is { } msgId ? lastForms.GetValueOrDefault(msgId) : null));
    }

    public async Task<WhatsAppConversationRow?> FindAsync(WhatsAppInbox? inbox, Guid id, CancellationToken ct)
    {
        if (await Rows(inbox).Where(row => row.Id == id).SingleOrDefaultAsync(ct) is not { } row) return null;
        var lastForms = inbox is null || row.LastFormMessageId is null
            ? new Dictionary<Guid, WhatsAppConversationLastFormResponse>()
            : await ResolveLastFormsAsync([row], ct);
        return Row(row, row.LastFormMessageId is { } msgId ? lastForms.GetValueOrDefault(msgId) : null);
    }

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
        var page = (await (inbox is null ? Project(PlatformMessages(chatId)) : Project(OrganizationMessages(chatId))).ToPagedResultAsync(request, ct))
            .Map(Message);
        return inbox is null ? page : page.WithItems(await AttachMessageFormsAsync(chatId, page.Items, ct));
    }

    public async Task<WhatsAppChatMessageResponse?> FindMessageAsync(WhatsAppInbox? inbox, Guid chatId, Guid messageId, CancellationToken ct)
    {
        var rows = inbox is null
            ? Project(PlatformMessages(chatId).Where(message => message.Id == messageId))
            : Project(OrganizationMessages(chatId).Where(message => message.Id == messageId));
        if (await rows.SingleOrDefaultAsync(ct) is not { } row) return null;
        var message = Message(row);
        return inbox is null ? message : (await AttachMessageFormsAsync(chatId, [message], ct))[0];
    }

    public async Task<IReadOnlyDictionary<Guid, Guid>> ListSessionRecordIdsAsync(IReadOnlyCollection<Guid> sessionIds, CancellationToken ct)
    {
        if (sessionIds.Count == 0) return new Dictionary<Guid, Guid>();
        var tenantId = tenant.RequiredTenantId;
        Guid[] ids = [.. sessionIds];
        return await context.Set<WhatsAppFlowSession>().AsNoTracking()
            .Where(session => session.TenantId == tenantId && ids.Contains(session.Id) && session.RecordId != null)
            .ToDictionaryAsync(session => session.Id, session => session.RecordId!.Value, ct);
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

    public Task<bool> ExistsPendingOutboundAsync(Guid chatId, CancellationToken ct)
    {
        var tenantId = tenant.RequiredTenantId;
        return (from message in context.Set<WhatsAppChatMessage>().AsNoTracking()
                where message.TenantId == tenantId
                    && message.ChatId == chatId
                    && message.Direction == WhatsAppMessageDirection.Outbound
                    && message.Status == WhatsAppChatMessageStatus.Pending
                    && message.OutboxMessageId != null
                join outbox in context.OutboxMessages.AsNoTracking()
                    on message.OutboxMessageId equals outbox.Id
                where outbox.Status == OutboxStatus.Pending
                select message.Id).AnyAsync(ct);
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
                   LastFormMessageId = chat.LastFormMessageId,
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

    private async Task<IReadOnlyDictionary<Guid, WhatsAppConversationLastFormResponse>> ResolveLastFormsAsync(
        IReadOnlyList<ConversationProjection> rows,
        CancellationToken ct)
    {
        Guid[] messageIds = [.. rows.Select(row => row.LastFormMessageId).OfType<Guid>().Distinct()];
        if (messageIds.Length == 0)
        {
            return new Dictionary<Guid, WhatsAppConversationLastFormResponse>();
        }

        var tenantId = tenant.RequiredTenantId;
        var formMessages = await (
            from message in context.Set<WhatsAppChatMessage>().AsNoTracking()
            where message.TenantId == tenantId
                && messageIds.Contains(message.Id)
                && message.Kind == WhatsAppChatMessageKind.Form
            from outbox in context.OutboxMessages.AsNoTracking().Where(outbox => outbox.Id == message.OutboxMessageId).DefaultIfEmpty()
            from session in context.Set<WhatsAppFlowSession>().AsNoTracking()
                .Where(session => session.TenantId == tenantId && session.Id == message.FlowSessionId)
                .DefaultIfEmpty()
            select new LastFormProjection(
                message.Id,
                message.Direction,
                message.Status,
                message.FailureReason,
                outbox == null ? null : outbox.Status,
                outbox == null ? null : outbox.LastErrorCode,
                message.FlowSessionId,
                session == null ? null : session.FormName,
                session == null ? null : session.State))
            .ToArrayAsync(ct);

        var result = new Dictionary<Guid, WhatsAppConversationLastFormResponse>(formMessages.Length);
        foreach (var entry in formMessages)
        {
            result[entry.MessageId] = DeriveLastForm(entry);
        }

        return result;
    }

    private static WhatsAppConversationLastFormResponse DeriveLastForm(LastFormProjection entry)
    {
        if (entry.Direction == WhatsAppMessageDirection.Outbound)
        {
            var (status, _) = ResolveOutboundStatus(entry.Status, entry.FailureReason, entry.OutboxStatus, entry.OutboxError);
            var outboundState = status switch
            {
                WhatsAppChatMessageStatus.Failed => WhatsAppConversationLastFormState.SendFailed,
                WhatsAppChatMessageStatus.Uncertain => WhatsAppConversationLastFormState.Unconfirmed,
                _ => WhatsAppConversationLastFormState.Sent,
            };
            return new WhatsAppConversationLastFormResponse(entry.SessionFormName, outboundState);
        }

        if (entry.FlowSessionId is null || entry.SessionState is null)
        {
            return new WhatsAppConversationLastFormResponse(FormName: null, WhatsAppConversationLastFormState.Unrecognized);
        }

        var inboundState = entry.SessionState.Value switch
        {
            WhatsAppFlowSessionState.Pending => WhatsAppConversationLastFormState.Saving,
            WhatsAppFlowSessionState.Completed => WhatsAppConversationLastFormState.Saved,
            _ => WhatsAppConversationLastFormState.NotSaved,
        };
        return new WhatsAppConversationLastFormResponse(entry.SessionFormName, inboundState);
    }

    private async Task<IReadOnlyList<WhatsAppChatMessageResponse>> AttachMessageFormsAsync(
        Guid chatId,
        IReadOnlyList<WhatsAppChatMessageResponse> items,
        CancellationToken ct)
    {
        Guid[] formMessageIds =
        [
            .. items
                .Where(item => item.Kind == WhatsAppChatMessageKind.Form)
                .Select(item => item.Id),
        ];

        if (formMessageIds.Length == 0)
        {
            return items;
        }

        var tenantId = tenant.RequiredTenantId;
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var details = await (
            from message in context.Set<WhatsAppChatMessage>().AsNoTracking()
            where message.TenantId == tenantId && message.ChatId == chatId && formMessageIds.Contains(message.Id)
            from session in context.Set<WhatsAppFlowSession>().AsNoTracking()
                .Where(session => session.TenantId == tenantId && session.Id == message.FlowSessionId)
                .DefaultIfEmpty()
            select new FormMessageDetail(
                message.Id,
                message.Direction,
                message.FlowSessionId,
                session == null ? null : session.FormName,
                session == null ? null : session.VersionNumber,
                session == null ? null : session.State,
                session == null ? null : session.ExpiresAtUtc,
                session == null ? null : session.RecordNumber,
                session == null ? null : session.ErrorCode,
                session == null ? null : session.ErrorFieldLabel,
                session == null ? null : session.ResponseMessageId,
                message.Direction == WhatsAppMessageDirection.Inbound
                    && message.FlowSessionId != null
                    && !context.Set<WhatsAppChatMessage>().Any(sent =>
                        sent.TenantId == tenantId
                        && sent.ChatId == chatId
                        && sent.FlowSessionId == message.FlowSessionId
                        && sent.Direction == WhatsAppMessageDirection.Outbound
                        && sent.Text != null)))
            .ToDictionaryAsync(detail => detail.MessageId, ct);

        return
        [
            .. items.Select(item => details.TryGetValue(item.Id, out var detail)
                ? item with { Form = BuildInitialForm(detail, nowUtc) }
                : item),
        ];
    }

    private static WhatsAppConversationRow Row(ConversationProjection row, WhatsAppConversationLastFormResponse? lastForm) =>
        new(row.Id, row.Inbox, row.ContactId, row.ContactName,
            row.Tags is null ? [] : [.. row.Tags], row.MemberUserId, row.WaId, row.LastMessagePreview, row.LastMessageAtUtc, row.AwaitingReply,
            row.TeamId, row.TeamName, row.AssigneeUserId, row.AssigneeMemberId, row.LastInboundAtUtc, row.ChannelId, row.ChannelNumber,
            row.ChannelStatus, row.Version, row.Linked, row.ContactConsent, row.ChannelWabaId,
            row.ChannelRestrictedUntilUtc, row.ChannelIsPermanentlyRestricted, lastForm);

    private IQueryable<MessageProjection> Project<T>(IQueryable<T> messages) where T : WhatsAppChatMessageBase =>
        from message in messages
        from outbox in context.OutboxMessages.AsNoTracking().Where(outbox => outbox.Id == message.OutboxMessageId).DefaultIfEmpty()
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
            ReviewedByName = message.ReviewedByName,
            ReviewedAtUtc = message.ReviewedAtUtc,
            SentFromPhone = message.SentFromPhone,
        };

    private static WhatsAppChatMessageResponse Message(MessageProjection row)
    {
        var (status, reason) = row.Direction == WhatsAppMessageDirection.Inbound || row.Kind == WhatsAppChatMessageKind.Note
            ? (row.Status, row.FailureReason)
            : ResolveOutboundStatus(row.Status, row.FailureReason, row.OutboxStatus, row.OutboxError);
        return new(row.Id, row.Kind, row.Direction, row.Author, row.Text, row.MediaKind, status, reason, row.CreatedAtUtc)
        {
            ReviewedByName = row.ReviewedByName,
            ReviewedAtUtc = row.ReviewedAtUtc,
            SentFromPhone = row.SentFromPhone,
        };
    }

    private static WhatsAppChatMessageFormResponse BuildInitialForm(FormMessageDetail row, DateTime nowUtc)
    {
        if (row.Direction == WhatsAppMessageDirection.Outbound)
        {
            var outboundState = row.SessionState == WhatsAppFlowSessionState.Completed
                ? WhatsAppMessageFormState.Answered
                : row.SessionState == WhatsAppFlowSessionState.Expired
                    || (row.SessionState == WhatsAppFlowSessionState.Pending
                        && row.SessionResponseMessageId is null
                        && row.SessionExpiresAtUtc is { } expiresAtUtc
                        && expiresAtUtc <= nowUtc)
                    ? WhatsAppMessageFormState.Unanswered
                    : WhatsAppMessageFormState.Waiting;

            return new WhatsAppChatMessageFormResponse(
                SessionId: row.FlowSessionId,
                FormName: row.SessionFormName,
                VersionNumber: row.SessionVersionNumber,
                State: outboundState,
                ErrorCode: null,
                ErrorFieldLabel: null,
                DisplayNumber: null,
                Values: null,
                CanReadValues: false);
        }

        if (row.FlowSessionId is null || row.SessionState is null)
        {
            return new WhatsAppChatMessageFormResponse(
                SessionId: null,
                FormName: null,
                VersionNumber: null,
                State: WhatsAppMessageFormState.Unrecognized,
                ErrorCode: null,
                ErrorFieldLabel: null,
                DisplayNumber: null,
                Values: null,
                CanReadValues: false);
        }

        return row.SessionState.Value switch
        {
            WhatsAppFlowSessionState.Pending => new WhatsAppChatMessageFormResponse(
                row.FlowSessionId,
                row.SessionFormName,
                row.SessionVersionNumber,
                WhatsAppMessageFormState.Saving,
                ErrorCode: null,
                ErrorFieldLabel: null,
                DisplayNumber: null,
                Values: null,
                CanReadValues: false),
            WhatsAppFlowSessionState.Expired => new WhatsAppChatMessageFormResponse(
                row.FlowSessionId,
                row.SessionFormName,
                row.SessionVersionNumber,
                WhatsAppMessageFormState.Late,
                ErrorCode: row.SessionErrorCode ?? WhatsAppErrors.FlowSessionExpiredCode,
                ErrorFieldLabel: null,
                DisplayNumber: null,
                Values: null,
                CanReadValues: false),
            WhatsAppFlowSessionState.Rejected => new WhatsAppChatMessageFormResponse(
                row.FlowSessionId,
                row.SessionFormName,
                row.SessionVersionNumber,
                WhatsAppMessageFormState.Rejected,
                ErrorCode: row.SessionErrorCode,
                ErrorFieldLabel: row.SessionErrorFieldLabel,
                DisplayNumber: null,
                Values: null,
                CanReadValues: false),
            _ => new WhatsAppChatMessageFormResponse(
                row.FlowSessionId,
                row.SessionFormName,
                row.SessionVersionNumber,
                WhatsAppMessageFormState.Saved,
                ErrorCode: row.OutboundFormTextCleared ? WhatsAppErrors.MessageUnavailableCode : null,
                ErrorFieldLabel: null,
                DisplayNumber: row.SessionRecordNumber,
                Values: null,
                CanReadValues: false),
        };
    }

    private static (WhatsAppChatMessageStatus Status, string? Reason) ResolveOutboundStatus(
        WhatsAppChatMessageStatus messageStatus,
        string? failureReason,
        OutboxStatus? outboxStatus,
        string? outboxError)
    {
        if (messageStatus == WhatsAppChatMessageStatus.Read)
            return (WhatsAppChatMessageStatus.Read, null);
        if (messageStatus == WhatsAppChatMessageStatus.Delivered)
            return (WhatsAppChatMessageStatus.Delivered, null);
        if (messageStatus == WhatsAppChatMessageStatus.Failed)
            return (WhatsAppChatMessageStatus.Failed, failureReason);
        if (outboxStatus is OutboxStatus.Failed or OutboxStatus.Cancelled)
            return (WhatsAppChatMessageStatus.Failed, outboxError);
        if (messageStatus == WhatsAppChatMessageStatus.Sent || outboxStatus == OutboxStatus.Sent)
            return (WhatsAppChatMessageStatus.Sent, null);
        if (messageStatus == WhatsAppChatMessageStatus.Uncertain || outboxStatus == OutboxStatus.Uncertain)
            return (WhatsAppChatMessageStatus.Uncertain, null);
        return (messageStatus, failureReason);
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
        public Guid? LastFormMessageId { get; init; }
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

    private sealed record LastFormProjection(
        Guid MessageId,
        WhatsAppMessageDirection Direction,
        WhatsAppChatMessageStatus Status,
        string? FailureReason,
        OutboxStatus? OutboxStatus,
        string? OutboxError,
        Guid? FlowSessionId,
        string? SessionFormName,
        WhatsAppFlowSessionState? SessionState);

    private sealed record FormMessageDetail(
        Guid MessageId,
        WhatsAppMessageDirection Direction,
        Guid? FlowSessionId,
        string? SessionFormName,
        int? SessionVersionNumber,
        WhatsAppFlowSessionState? SessionState,
        DateTime? SessionExpiresAtUtc,
        string? SessionRecordNumber,
        string? SessionErrorCode,
        string? SessionErrorFieldLabel,
        Guid? SessionResponseMessageId,
        bool OutboundFormTextCleared);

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
        public string? ReviewedByName { get; init; }
        public DateTime? ReviewedAtUtc { get; init; }
        public bool SentFromPhone { get; init; }
    }
}

using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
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
internal sealed partial class WhatsAppConversationReader(ApplicationDbContext context, ITenantContext tenant, TimeProvider clock,
    IWhatsAppChatRetentionPolicy retention)
    : IWhatsAppConversationReader
{
    public async Task<IReadOnlyList<WhatsAppLiveNoticeRouteRow>> ListLiveNoticeRoutesAsync(
        IReadOnlyCollection<Guid> chatIds, CancellationToken ct)
    {
        if (chatIds.Count == 0) return [];
        var organizationId = tenant.RequiredTenantId;
        var ids = chatIds.ToArray();
        return await (from chat in context.Set<WhatsAppChat>().AsNoTracking()
                      join channel in context.Set<WhatsAppChannel>().AsNoTracking() on chat.ChannelId equals channel.Id
                      where chat.TenantId == organizationId && channel.OrganizationId == organizationId && ids.Contains(chat.Id)
                      select new WhatsAppLiveNoticeRouteRow(chat.Id, chat.Inbox, channel.CompanyId)).ToArrayAsync(ct);
    }

    public async Task<PagedResult<WhatsAppConversationRow>> ListAsync(WhatsAppInbox? inbox, WhatsAppConversationListRequest request, Guid userId,
        CancellationToken ct)
    {
        var cutoffUtc = await retention.CutoffUtcAsync(inbox is null, clock.GetUtcNow().UtcDateTime, ct);
        var rows = Rows(inbox, cutoffUtc);
        if (request.TeamId is { } teamId) rows = rows.Where(row => row.TeamId == teamId);
        rows = request.State switch
        {
            WhatsAppConversationFilter.Untaken => rows.Where(row => row.AssigneeUserId == null),
            WhatsAppConversationFilter.Mine => rows.Where(row => row.AssigneeUserId == userId),
            WhatsAppConversationFilter.NeedsPerson => rows.Where(row => row.NeedsPersonAtUtc != null),
            _ => rows,
        };
        var page = await rows.ApplySearch(request.Search, row => row.ContactName, row => row.WaId)
            .OrderByDescending(row => row.LastMessageAtUtc).ThenByDescending(row => row.Id).ToPagedResultAsync(request, ct);
        var lastForms = inbox is null
            ? new Dictionary<Guid, WhatsAppConversationLastFormResponse>()
            : await ResolveLastFormsAsync(page.Items, cutoffUtc, ct);
        var filePreviews = await ListFilePreviewChatsAsync(inbox, page.Items, cutoffUtc, ct);
        return page.Map(row => Row(row, row.LastFormMessageId is { } msgId ? lastForms.GetValueOrDefault(msgId) : null,
            filePreviews.GetValueOrDefault(row.Id)));
    }

    public async Task<WhatsAppConversationRow?> FindAsync(WhatsAppInbox? inbox, Guid id, CancellationToken ct)
    {
        var cutoffUtc = await retention.CutoffUtcAsync(inbox is null, clock.GetUtcNow().UtcDateTime, ct);
        if (await Rows(inbox, cutoffUtc).Where(row => row.Id == id).SingleOrDefaultAsync(ct) is not { } row) return null;
        var lastForms = inbox is null || row.LastFormMessageId is null
            ? new Dictionary<Guid, WhatsAppConversationLastFormResponse>()
            : await ResolveLastFormsAsync([row], cutoffUtc, ct);
        var filePreviews = await ListFilePreviewChatsAsync(inbox, [row], cutoffUtc, ct);
        return Row(row, row.LastFormMessageId is { } msgId ? lastForms.GetValueOrDefault(msgId) : null, filePreviews.GetValueOrDefault(row.Id));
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
        var cutoffUtc = await retention.CutoffUtcAsync(inbox is null, clock.GetUtcNow().UtcDateTime, ct);
        var page = (await Messages(inbox, chatId, cutoffUtc).ToPagedResultAsync(request, ct))
            .Map(Message);
        return page.WithItems(await AttachMessageDetailsAsync(inbox, chatId, page.Items, cutoffUtc, ct));
    }

    public async Task<WhatsAppChatMessageResponse?> FindMessageAsync(WhatsAppInbox? inbox, Guid chatId, Guid messageId, CancellationToken ct)
    {
        var cutoffUtc = await retention.CutoffUtcAsync(inbox is null, clock.GetUtcNow().UtcDateTime, ct);
        var rows = Messages(inbox, chatId, cutoffUtc);
        if (await rows.SingleOrDefaultAsync(message => message.Id == messageId, ct) is not { } row) return null;
        return (await AttachMessageDetailsAsync(inbox, chatId, [Message(row)], cutoffUtc, ct))[0];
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

    private IQueryable<MessageProjection> Messages(WhatsAppInbox? inbox, Guid chatId, DateTime cutoffUtc) =>
        inbox is null
            ? Project(PlatformMessages(chatId, cutoffUtc), cutoffUtc)
            : Project(OrganizationMessages(chatId, cutoffUtc), cutoffUtc);

    private IQueryable<PlatformWhatsAppChatMessage> PlatformMessages(Guid chatId, DateTime cutoffUtc) =>
        context.Set<PlatformWhatsAppChatMessage>().AsNoTracking().Where(message => message.ChatId == chatId && message.CreatedAtUtc > cutoffUtc);

    private IQueryable<WhatsAppChatMessage> OrganizationMessages(Guid chatId, DateTime cutoffUtc)
    {
        var tenantId = tenant.RequiredTenantId;
        // WA-Chats-Respuesta s7. Tras el vencimiento solo sobrevive la referencia a la respuesta de Formularios.
        // La lectura de sus valores sigue en WhatsAppFormCardBuilder, con los permisos vigentes del registro.
        return context.Set<WhatsAppChatMessage>().AsNoTracking()
            .Where(message => message.TenantId == tenantId && message.ChatId == chatId
                && (message.CreatedAtUtc > cutoffUtc
                    || (message.Kind == WhatsAppChatMessageKind.Form && message.Direction == WhatsAppMessageDirection.Inbound
                        && context.Set<WhatsAppFlowSession>().Any(session => session.TenantId == tenantId
                            && session.ConversationId == chatId && session.Id == message.FlowSessionId
                            && session.ResponseMessageId == message.Id && session.State == WhatsAppFlowSessionState.Completed
                            && (session.RecordId ?? Guid.Empty) != Guid.Empty))));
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

    public async Task<IReadOnlyList<WhatsAppWaitingRow>> ListWaitingAsync(bool platform, bool assistantAttends, CancellationToken ct) =>
        platform ? await WaitingByTeam(PlatformWaiting()).ToArrayAsync(ct) : await WaitingByTeam(Waiting(assistantAttends)).ToArrayAsync(ct);

    public Task<bool> ExistsOtherWaitingAsync(bool platform, Guid teamId, Guid chatId, bool assistantAttends, CancellationToken ct) =>
        platform
            ? PlatformWaiting().AnyAsync(chat => chat.TeamId == teamId && chat.Id != chatId, ct)
            : Waiting(assistantAttends).AnyAsync(chat => chat.TeamId == teamId && chat.Id != chatId, ct);

    private static IQueryable<WhatsAppWaitingRow> WaitingByTeam<T>(IQueryable<T> waiting) where T : WhatsAppChatBase =>
        waiting.GroupBy(chat => chat.TeamId!.Value)
            .Select(group => new WhatsAppWaitingRow(group.Key, group.Count(), group.Min(chat => chat.WaitingSinceUtc!.Value)));

    private IQueryable<PlatformWhatsAppChat> PlatformWaiting() => context.Set<PlatformWhatsAppChat>().AsNoTracking()
        .Where(chat => chat.TeamId != null && chat.AssigneeUserId == null && chat.WaitingSinceUtc != null);

    /// <summary>
    /// <see cref="WhatsAppChatBase.WaitsForPersonSince"/> en SQL: la cantidad, desde cuándo y si queda alguien salen de acá. La consulta del
    /// arranque (<c>list_whatsapp_organizations_with_open_waits</c>) trae organizaciones de más, y quién espera se decide con esta.
    /// </summary>
    private IQueryable<WhatsAppChat> Waiting(bool assistantAttends)
    {
        var tenantId = tenant.RequiredTenantId;
        return context.Set<WhatsAppChat>().AsNoTracking()
            .Where(chat => chat.TenantId == tenantId && chat.TeamId != null && chat.AssigneeUserId == null && chat.WaitingSinceUtc != null
                && (chat.AttentionMode == WhatsAppAttentionMode.Person || chat.WaitingAfterPauseMessageId != null
                    || (!assistantAttends && chat.AwaitingReply)));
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

    private IQueryable<ConversationProjection> PlatformRows(IQueryable<WhatsAppChannel> channels, DateTime cutoffUtc)
    {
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
                   LastMessagePreview = chat.LastMessageAtUtc > cutoffUtc ? chat.LastMessagePreview : null,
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
    }

    private IQueryable<ConversationProjection> Rows(WhatsAppInbox? inbox, DateTime cutoffUtc)
    {
        var channels = context.Set<WhatsAppChannel>().AsNoTracking();
        if (inbox is null) return PlatformRows(channels, cutoffUtc);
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
                   LastMessagePreview = chat.LastMessageAtUtc > cutoffUtc ? chat.LastMessagePreview : null,
                   LastFormMessageId = chat.LastMessageAtUtc > cutoffUtc ? chat.LastFormMessageId : null,
                   LastMessageAtUtc = chat.LastMessageAtUtc,
                   AwaitingReply = chat.AwaitingReply,
                   TeamId = chat.TeamId,
                   TeamName = team == null ? null : team.Name,
                   AssigneeUserId = chat.AssigneeUserId,
                   AssigneeMemberId = member == null ? null : member.Id,
                   LastInboundAtUtc = chat.LastInboundAtUtc,
                   ChannelId = channel.Id,
                   Linked = context.Set<WhatsAppConversationLink>().Any(link => link.ChatId == chat.Id && link.State == WhatsAppConversationLinkState.Linked),
                   ChannelNumber = channel.DisplayNumber,
                   ChannelStatus = channel.Status,
                   ChannelRestrictedUntilUtc = channel.RestrictedUntilUtc,
                   ChannelIsPermanentlyRestricted = channel.IsPermanentlyRestricted,
                   Version = chat.Version,
                   ChannelWabaId = channel.WabaId,
                   ContactConsent = customer == null ? null : customer.Consent,
                   AttentionMode = chat.AttentionMode,
                   AssignedAssistantId = team == null ? null : team.AssistantId,
                   BotMenuPending = chat.AssistantTeamMenuOutboxId != null,
                   Pinned = chat.Pinned,
                   NeedsPersonAtUtc = chat.NeedsPersonAtUtc,
                   NeedsPersonReason = chat.NeedsPersonReason,
                   NeedsPersonReplyLimit = chat.NeedsPersonReplyLimit,
               };
    }

    private async Task<IReadOnlyDictionary<Guid, WhatsAppConversationLastFormResponse>> ResolveLastFormsAsync(
        IReadOnlyList<ConversationProjection> rows, DateTime cutoffUtc,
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
                && messageIds.Contains(message.Id) && message.CreatedAtUtc > cutoffUtc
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
            WhatsAppFlowSessionState.Pending or WhatsAppFlowSessionState.Receiving => WhatsAppConversationLastFormState.Saving,
            WhatsAppFlowSessionState.Completed => WhatsAppConversationLastFormState.Saved,
            _ => WhatsAppConversationLastFormState.NotSaved,
        };
        return new WhatsAppConversationLastFormResponse(entry.SessionFormName, inboundState);
    }

    private async Task<IReadOnlyList<WhatsAppChatMessageResponse>> AttachMessageFormsAsync(
        Guid chatId,
        IReadOnlyList<WhatsAppChatMessageResponse> items, DateTime cutoffUtc,
        CancellationToken ct)
    {
        Guid[] formMessageIds =
        [
            .. items
                .Where(item => item.Kind is WhatsAppChatMessageKind.Form or WhatsAppChatMessageKind.LocationRequest)
                .Select(item => item.Id),
        ];

        if (formMessageIds.Length == 0)
        {
            return items;
        }

        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var details = await FormDetails(chatId, formMessageIds, cutoffUtc).ToDictionaryAsync(detail => detail.MessageId, ct);
        return
        [
            .. items.Select(item => details.TryGetValue(item.Id, out var detail)
                ? WithFormOrLocationRequest(item, detail, nowUtc)
                : item),
        ];
    }

    private IQueryable<WhatsAppFormMessageRow> FormDetails(Guid chatId, Guid[] formMessageIds, DateTime cutoffUtc)
    {
        var tenantId = tenant.RequiredTenantId;
        var visibleSends = VisibleFormSends(tenantId, chatId, cutoffUtc);
        var retrying = RetryingInboundMessages(tenantId, chatId);
        return
            from message in context.Set<WhatsAppChatMessage>().AsNoTracking()
            where message.TenantId == tenantId && message.ChatId == chatId && formMessageIds.Contains(message.Id)
            from session in context.Set<WhatsAppFlowSession>().AsNoTracking()
                .Where(session => session.TenantId == tenantId && session.Id == message.FlowSessionId)
                .DefaultIfEmpty()
            select new WhatsAppFormMessageRow(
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
                    && (message.CreatedAtUtc <= cutoffUtc || !visibleSends.Any(sent => sent.FlowSessionId == message.FlowSessionId)),
                session == null ? null : session.ExpectedFileCount,
                session != null && session.State == WhatsAppFlowSessionState.Receiving
                    && message.Direction == WhatsAppMessageDirection.Inbound
                    && message.Id == session.ResponseMessageId
                    && retrying.Any(inbound => inbound.Wamid == message.Wamid),
                session == null ? null : session.LocationState);
    }

    private IQueryable<WhatsAppChatMessage> VisibleFormSends(Guid tenantId, Guid chatId, DateTime cutoffUtc) =>
        context.Set<WhatsAppChatMessage>().AsNoTracking()
            .Where(sent => sent.TenantId == tenantId && sent.ChatId == chatId && sent.Direction == WhatsAppMessageDirection.Outbound
                && sent.CreatedAtUtc > cutoffUtc && sent.Text != null);

    private IQueryable<WhatsAppMessage> RetryingInboundMessages(Guid tenantId, Guid chatId) =>
        from chat in context.Set<WhatsAppChat>().AsNoTracking()
        join channel in context.Set<WhatsAppChannel>() on chat.ChannelId equals channel.Id
        join inbound in context.Set<WhatsAppMessage>() on channel.PhoneNumberId equals inbound.PhoneNumberId
        where chat.Id == chatId && chat.TenantId == tenantId
            && inbound.ChannelId == chat.ChannelId
            && inbound.EventType == WhatsAppMessage.InboundEventType
            && inbound.Status == WhatsAppMessageStatus.Failed
            && inbound.NextAttemptAtUtc != null
        select inbound;

    private static WhatsAppChatMessageResponse WithFormOrLocationRequest(WhatsAppChatMessageResponse item, WhatsAppFormMessageRow detail,
        DateTime nowUtc)
    {
        if (item.Kind != WhatsAppChatMessageKind.LocationRequest)
            return item with { Form = WhatsAppFormMessageStateBuilder.Build(detail, nowUtc) };

        var state = detail.LocationState switch
        {
            WhatsAppFlowLocationState.Received => "Received",
            WhatsAppFlowLocationState.Skipped => "Skipped",
            _ when detail.SessionExpiresAtUtc <= nowUtc => "Expired",
            _ => "Waiting",
        };
        return detail.SessionFormName is { } name ? item with { Text = null, LocationRequest = new(name, state) } : item;
    }

    private static WhatsAppConversationRow Row(ConversationProjection row, WhatsAppConversationLastFormResponse? lastForm,
        string? filePreview) =>
        new(row.Id, row.Inbox, row.ContactId, row.ContactName,
            row.Tags is null ? [] : [.. row.Tags], row.MemberUserId, row.WaId,
            filePreview ?? row.LastMessagePreview, row.LastMessageAtUtc, row.AwaitingReply,
            row.TeamId, row.TeamName, row.AssigneeUserId, row.AssigneeMemberId, row.LastInboundAtUtc, row.ChannelId, row.ChannelNumber,
            row.ChannelStatus, row.Version, row.Linked, row.ContactConsent, row.ChannelWabaId,
            row.ChannelRestrictedUntilUtc, row.ChannelIsPermanentlyRestricted, lastForm)
        {
            AttentionMode = row.AttentionMode,
            AssignedAssistantId = row.AssignedAssistantId,
            BotMenuPending = row.BotMenuPending,
            Pinned = row.Pinned,
            NeedsPersonAtUtc = row.NeedsPersonAtUtc,
            NeedsPersonReason = row.NeedsPersonReason,
            NeedsPersonReplyLimit = row.NeedsPersonReplyLimit,
        };

    private IQueryable<MessageProjection> Project<T>(IQueryable<T> messages, DateTime cutoffUtc) where T : WhatsAppChatMessageBase =>
        from message in messages
        let visible = message.CreatedAtUtc > cutoffUtc
        from outbox in context.OutboxMessages.AsNoTracking().Where(outbox => outbox.Id == message.OutboxMessageId).DefaultIfEmpty()
        orderby message.CreatedAtUtc descending, message.Id descending
        select new MessageProjection
        {
            Id = message.Id,
            Kind = message.Kind,
            Direction = message.Direction,
            Author = visible ? message.AuthorName : null,
            Text = visible ? message.Text : null,
            MediaKind = visible ? message.MediaKind : null,
            Status = visible ? message.Status : WhatsAppChatMessageStatus.Received,
            FailureReason = visible ? message.FailureReason : null,
            CreatedAtUtc = message.CreatedAtUtc,
            OutboxStatus = outbox == null ? null : outbox.Status,
            OutboxError = outbox == null ? null : outbox.LastErrorCode,
            ReviewedByName = visible ? message.ReviewedByName : null,
            ReviewedAtUtc = visible ? message.ReviewedAtUtc : null,
            SentFromPhone = visible && message.SentFromPhone,
            FormNoticeKind = typeof(T) == typeof(WhatsAppChatMessage) && visible
                ? EF.Property<WhatsAppFormNoticeKind?>(message, nameof(WhatsAppChatMessage.FormNoticeKind)) : null,
            FormNoticeName = typeof(T) == typeof(WhatsAppChatMessage) && visible
                ? EF.Property<string?>(message, nameof(WhatsAppChatMessage.FormNoticeName)) : null,
            SharedContactData = typeof(T) == typeof(WhatsAppChatMessage) && visible
                ? EF.Property<string?>(message, nameof(WhatsAppChatMessage.SharedContactData)) : null,
            Transcript = typeof(T) == typeof(WhatsAppChatMessage) && visible
                ? EF.Property<string?>(message, nameof(WhatsAppChatMessage.Transcript)) : null,
            TranscriptionFailed = typeof(T) == typeof(WhatsAppChatMessage) && visible
                ? EF.Property<bool?>(message, nameof(WhatsAppChatMessage.TranscriptionFailed)) : null,
            AssistantActionId = typeof(T) == typeof(WhatsAppChatMessage) && visible
                ? context.Set<WhatsAppAssistantAction>().Where(action => action.TenantId == tenant.TenantId &&
                    action.ChatId == message.ChatId && action.MessageId == message.Id).Select(action => (Guid?)action.Id).FirstOrDefault()
                : null,
        };

    private static WhatsAppChatMessageResponse Message(MessageProjection row)
    {
        var (status, reason) = row.Direction == WhatsAppMessageDirection.Inbound || row.Kind == WhatsAppChatMessageKind.Note
            ? (row.Status, row.FailureReason)
            : ResolveOutboundStatus(row.Status, row.FailureReason, row.OutboxStatus, row.OutboxError);
        var isLocation = row.Kind == WhatsAppChatMessageKind.Location;
        var point = isLocation ? StructuredRecordLocation.Read(row.Text) : null;
        return new(row.Id, row.Kind, row.Direction, row.Author, isLocation ? null : row.Text, row.MediaKind, status, reason, row.CreatedAtUtc)
        {
            ReviewedByName = row.ReviewedByName,
            ReviewedAtUtc = row.ReviewedAtUtc,
            SentFromPhone = row.SentFromPhone,
            FormNotice = row.FormNoticeKind is { } kind && row.FormNoticeName is { } name ? new(kind, name) : null,
            AssistantActionId = row.AssistantActionId,
            Transcript = row.Transcript,
            TranscriptionFailed = row.TranscriptionFailed,
            Location = point is null ? null : new(point.Latitude, point.Longitude),
            SharedContact = row.Kind == WhatsAppChatMessageKind.Media && row.Direction == WhatsAppMessageDirection.Inbound
                ? WhatsAppSharedContact.Read(row.SharedContactData) : null,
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
        public WhatsAppAttentionMode? AttentionMode { get; init; }
        public Guid? AssignedAssistantId { get; init; }
        public bool BotMenuPending { get; init; }
        public bool? Pinned { get; init; }
        public DateTime? NeedsPersonAtUtc { get; init; }
        public WhatsAppNeedsPersonReason? NeedsPersonReason { get; init; }
        public int? NeedsPersonReplyLimit { get; init; }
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
        public WhatsAppFormNoticeKind? FormNoticeKind { get; init; }
        public string? FormNoticeName { get; init; }
        public Guid? AssistantActionId { get; init; }
        public string? SharedContactData { get; init; }
        public string? Transcript { get; init; }
        public bool? TranscriptionFailed { get; init; }
    }
}

using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Persistence;

/// <summary>
/// Las difusiones con sus resultados. El estado de un destinatario que salió se lee del envío: fallido si el outbox no lo
/// pudo mandar; si no, lo último que informó Meta en la fila «accepted» (enviado, entregado, leído o fallido). Mientras Meta no
/// avise nada, lo que la cola dejó «Sin confirmar» se lee así (decisión 255): no cuenta como enviado ni como «No llegó».
/// </summary>
internal sealed class WhatsAppBroadcastReader(ApplicationDbContext context, ITenantContext tenant, TimeProvider clock) : IWhatsAppBroadcastReader
{
    // Las columnas con un dato de la tabla de difusiones (264). Entregados y leídos se cuentan como en la fila y, antes de salir,
    // están vacíos (la raya), al final; la fecha es la de la fila (cuándo salió, si no para cuándo está), y la de alta mientras
    // no tiene ninguna, el orden de siempre.
    private static readonly SortMap<BroadcastSortRow> Sort = new()
    {
        ["name"] = row => row.Broadcast.Name,
        ["template"] = row => row.Broadcast.TemplateName,
        ["recipients"] = row => row.Broadcast.Recipients,
        ["status"] = row => row.Broadcast.Status,
        ["delivered"] = row => row.Delivered,
        ["read"] = row => row.Read,
        ["date"] = row => row.Broadcast.SentAtUtc ?? row.Broadcast.ScheduledAtUtc ?? row.Broadcast.CreatedAtUtc,
    };

    private static readonly SortDescriptor DefaultSort = new("date", Descending: true);

    // Los destinatarios de una difusión, por las columnas de su tabla; el estado por su circuito.
    private static readonly SortMap<RecipientProjection> RecipientSort = new()
    {
        ["contact"] = recipient => recipient.ContactName,
        ["number"] = recipient => recipient.WaId,
        ["status"] = recipient => recipient.Status,
        ["changedAtUtc"] = recipient => recipient.ChangedAtUtc,
    };

    private static readonly SortDescriptor DefaultRecipientSort = new("changedAtUtc", Descending: true);

    // Las difusiones de la ficha de un contacto, por las columnas de su tabla; la fecha es la de la fila (cuándo le salió) y el
    // estado, el de su destinatario, por su circuito. Sin orden pedido, la más nueva primero.
    private static readonly SortMap<ContactBroadcastRow> ContactBroadcastSort = new()
    {
        ["name"] = row => row.Name,
        ["sentAtUtc"] = row => row.SentAtUtc,
        ["status"] = row => row.Status,
    };

    private static readonly SortDescriptor DefaultContactBroadcastSort = new("sentAtUtc", Descending: true);

    public async Task<PagedResult<WhatsAppBroadcastResponse>> ListAsync(WhatsAppBroadcastListRequest request, CancellationToken ct)
    {
        var broadcasts = Broadcasts();
        if (request.Status is { } status) broadcasts = broadcasts.Where(broadcast => broadcast.Status == status);
        var recipients = Recipients();
        var page = await broadcasts.ApplySearch(request.Search, broadcast => broadcast.Name)
            .Select(broadcast => new BroadcastSortRow
            {
                Broadcast = broadcast,
                Delivered = broadcast.Status == WhatsAppBroadcastStatus.Sent || broadcast.Status == WhatsAppBroadcastStatus.Sending
                        || broadcast.Status == WhatsAppBroadcastStatus.Paused
                        || (broadcast.Status == WhatsAppBroadcastStatus.Cancelled && broadcast.StartedAtUtc != null)
                    ? recipients.Count(recipient => recipient.BroadcastId == broadcast.Id && (recipient.Status == WhatsAppRecipientStatus.Delivered
                        || recipient.Status == WhatsAppRecipientStatus.Read || recipient.Status == WhatsAppRecipientStatus.Replied)) : null,
                Read = broadcast.Status == WhatsAppBroadcastStatus.Sent || broadcast.Status == WhatsAppBroadcastStatus.Sending
                        || broadcast.Status == WhatsAppBroadcastStatus.Paused
                        || (broadcast.Status == WhatsAppBroadcastStatus.Cancelled && broadcast.StartedAtUtc != null)
                    ? recipients.Count(recipient => recipient.BroadcastId == broadcast.Id
                        && (recipient.Status == WhatsAppRecipientStatus.Read || recipient.Status == WhatsAppRecipientStatus.Replied)) : null,
            })
            .ApplySort(SortDescriptor.Parse(request.Sort), Sort, DefaultSort, row => row.Broadcast.Id)
            .Select(row => row.Broadcast)
            .ToPagedResultAsync(request, ct);
        return page.WithItems(await ResponsesAsync(page.Items, ct));
    }

    public Task<int> CountScheduledAsync(CancellationToken ct) =>
        Broadcasts().CountAsync(broadcast => broadcast.Status == WhatsAppBroadcastStatus.Scheduled, ct);

    public Task<int> CountPausedAsync(CancellationToken ct) =>
        Broadcasts().CountAsync(broadcast => broadcast.Status == WhatsAppBroadcastStatus.Paused, ct);

    public async Task<WhatsAppBroadcastResponse?> FindAsync(Guid id, CancellationToken ct) =>
        await Broadcasts().SingleOrDefaultAsync(broadcast => broadcast.Id == id, ct) is { } broadcast ? (await ResponsesAsync([broadcast], ct))[0] : null;

    public async Task<PagedResult<WhatsAppRecipientResponse>> ListRecipientsAsync(Guid broadcastId, WhatsAppBroadcastDetailRequest request, CancellationToken ct)
    {
        var recipients = Recipients().Where(recipient => recipient.BroadcastId == broadcastId);
        if (request.Status is { } status) recipients = recipients.Where(recipient => recipient.Status == status);
        var page = await recipients.ApplySearch(request.Search, recipient => recipient.ContactName, recipient => recipient.WaId)
            .ApplySort(SortDescriptor.Parse(request.Sort), RecipientSort, DefaultRecipientSort, recipient => recipient.Id)
            .ToPagedResultAsync(request, ct);
        return page.Map(recipient => new WhatsAppRecipientResponse(recipient.ContactId,
            recipient.ContactName, recipient.WaId, recipient.Status, recipient.FailureReason, recipient.ChangedAtUtc));
    }

    public Task<PagedResult<WhatsAppContactBroadcastResponse>> ListForContactAsync(Guid contactId, WhatsAppContactBroadcastListRequest request,
        CancellationToken ct) =>
        (from recipient in Recipients().Where(recipient => recipient.ContactId == contactId && recipient.Status != WhatsAppRecipientStatus.Pending)
         join broadcast in Broadcasts() on recipient.BroadcastId equals broadcast.Id
         select new ContactBroadcastRow
         {
             Id = recipient.Id,
             BroadcastId = broadcast.Id,
             Name = broadcast.Name,
             SentAtUtc = recipient.SentAtUtc ?? recipient.ChangedAtUtc,
             Status = recipient.Status,
         })
        .ApplySort(SortDescriptor.Parse(request.Sort), ContactBroadcastSort, DefaultContactBroadcastSort, row => row.Id)
        .Select(row => new WhatsAppContactBroadcastResponse(row.BroadcastId, row.Name, row.SentAtUtc, row.Status))
        .ToPagedResultAsync(request, ct);

    public Task<WhatsAppDueBroadcast?> FindNextDueAsync(DateTime nowUtc, CancellationToken ct) =>
        Broadcasts().Where(broadcast => broadcast.Status == WhatsAppBroadcastStatus.Sending || broadcast.Status == WhatsAppBroadcastStatus.Scheduled
                && (broadcast.ScheduledAtUtc == null || broadcast.ScheduledAtUtc <= nowUtc))
            .OrderBy(broadcast => broadcast.StartedAtUtc ?? broadcast.ScheduledAtUtc ?? broadcast.CreatedAtUtc).ThenBy(broadcast => broadcast.Id)
            .Select(broadcast => new WhatsAppDueBroadcast(broadcast.Id, broadcast.TemplateId, EF.Property<List<string>>(broadcast, "_variables")))
            .FirstOrDefaultAsync(ct);

    // Desde la cola, que es corta: un mensaje pendiente, sin reservar, de un destinatario de la organización.
    public Task<Guid?> FindNextQueuedAsync(CancellationToken ct) =>
        QueuedBroadcasts()
            .OrderBy(row => row.BroadcastId)
            .Select(row => (Guid?)row.BroadcastId)
            .FirstOrDefaultAsync(ct);

    public async Task<WhatsAppPauseBroadcastRow?> FindNextBlockedQueuedAsync(DateTime nowUtc, CancellationToken ct)
    {
        var tenantId = tenant.RequiredTenantId;
        var queued = await (from queuedRow in QueuedBroadcasts()
                            join broadcast in Broadcasts() on queuedRow.BroadcastId equals broadcast.Id
                            orderby broadcast.Id
                            select new { broadcast.Id, broadcast.TemplateId, broadcast.Status, broadcast.PausedChannelId, broadcast.PausedReason })
            .Distinct()
            .OrderBy(row => row.Id)
            .ToArrayAsync(ct);
        if (queued.Length == 0) return null;

        var channels = await context.Set<WhatsAppChannel>().AsNoTracking()
            .Where(channel => channel.OrganizationId == tenantId && channel.Status != WhatsAppNumberStatus.Disconnected)
            .ToArrayAsync(ct);
        var templateIds = queued.Select(row => row.TemplateId).Distinct().ToArray();
        var templateMap = await TemplatesMapAsync(templateIds, [.. channels.Select(c => c.WabaId).Distinct(StringComparer.Ordinal)], ct);

        foreach (var item in queued)
        {
            if (item.Status == WhatsAppBroadcastStatus.Paused)
                return new WhatsAppPauseBroadcastRow(item.Id, item.PausedChannelId, item.PausedReason ?? WhatsAppBroadcastPauseReason.ChannelUnavailable);
            var blocker = EvaluateBroadcastBlocker(item.TemplateId, channels, templateMap, nowUtc);
            if (blocker is not null)
                return new WhatsAppPauseBroadcastRow(item.Id, blocker.Value.Channel?.Id, blocker.Value.Reason);
        }
        return null;
    }

    private IQueryable<WhatsAppBroadcastRecipient> QueuedBroadcasts()
    {
        var tenantId = tenant.RequiredTenantId;
        return from outbox in context.OutboxMessages.AsNoTracking()
                   .Where(outbox => (outbox.Status == OutboxStatus.Pending || outbox.Status == OutboxStatus.Failed)
                       && outbox.NextAttemptAtUtc != null && outbox.LeaseId == null)
               join recipient in context.Set<WhatsAppBroadcastRecipient>().AsNoTracking()
                   .Where(recipient => recipient.TenantId == tenantId
                       && (recipient.Status == WhatsAppRecipientStatus.Sent || recipient.Status == WhatsAppRecipientStatus.Replied))
                   on (Guid?)outbox.Id equals recipient.OutboxMessageId
               select recipient;
    }

    public Task<int> CountContactsSentSinceAsync(DateTime sinceUtc, CancellationToken ct)
    {
        var tenantId = tenant.RequiredTenantId;
        return context.Set<WhatsAppBroadcastRecipient>().AsNoTracking()
            .Where(recipient => recipient.TenantId == tenantId && recipient.SentAtUtc >= sinceUtc).Select(recipient => recipient.CustomerId).Distinct().CountAsync(ct);
    }

    public async Task<WhatsAppBroadcastQueueRow> FindQueueWindowAsync(Guid channelId, DateTime fromSecondUtc, CancellationToken ct)
    {
        var tenantId = tenant.RequiredTenantId;
        var coexistence = await context.Set<WhatsAppChannel>().AsNoTracking()
            .Where(channel => channel.Id == channelId && channel.OrganizationId == tenantId)
            .Select(channel => channel.Coexistence)
            .SingleOrDefaultAsync(ct);
        var queued = PendingBroadcastOutbox(tenantId);
        var tailAtUtc = await queued
            .Where(message => message.NextAttemptAtUtc >= fromSecondUtc)
            .OrderByDescending(message => message.NextAttemptAtUtc)
            .Select(message => message.NextAttemptAtUtc)
            .FirstOrDefaultAsync(ct);
        if (tailAtUtc is not { } tail) return new WhatsAppBroadcastQueueRow(coexistence, null, 0);
        var tailSecondStartUtc = WhatsAppFeature.TruncateToSecond(tail);
        var tailSecondEndUtc = tailSecondStartUtc.AddSeconds(1);
        var tailCount = await queued
            .CountAsync(message => message.NextAttemptAtUtc >= tailSecondStartUtc && message.NextAttemptAtUtc < tailSecondEndUtc, ct);
        return new WhatsAppBroadcastQueueRow(coexistence, tailSecondStartUtc, tailCount);
    }

    // Solo lo que encoló una difusión (tiene su destinatario): las invitaciones y los avisos de la cuenta van por el mismo canal y
    // la misma prioridad, y no ocupan los segundos de las difusiones.
    private IQueryable<OutboxMessage> PendingBroadcastOutbox(Guid tenantId) =>
        context.OutboxMessages.AsNoTracking()
            .Where(message => message.Priority == OutboxPriority.Notice
                && message.TenantId == tenantId
                && message.Channel == "whatsapp"
                && (message.Status == OutboxStatus.Pending || message.Status == OutboxStatus.Failed)
                && context.Set<WhatsAppBroadcastRecipient>().Any(recipient => recipient.TenantId == tenantId
                    && recipient.OutboxMessageId == message.Id));

    private async Task<IReadOnlyList<WhatsAppBroadcastResponse>> ResponsesAsync(IReadOnlyList<WhatsAppBroadcast> broadcasts, CancellationToken ct)
    {
        if (broadcasts.Count == 0) return [];
        var ids = broadcasts.Select(broadcast => broadcast.Id).ToArray();
        var counts = (await Recipients().Where(recipient => ids.Contains(recipient.BroadcastId))
                .GroupBy(recipient => new { recipient.BroadcastId, recipient.Status })
                .Select(group => new { group.Key.BroadcastId, group.Key.Status, Count = group.Count() }).ToArrayAsync(ct))
            .ToLookup(row => row.BroadcastId);

        var paused = broadcasts.Where(broadcast => broadcast.Status == WhatsAppBroadcastStatus.Paused).ToArray();
        Dictionary<Guid, WhatsAppBroadcastPauseResponse> pauses = [];
        if (paused.Length > 0)
        {
            var nowUtc = clock.GetUtcNow().UtcDateTime;
            var tenantId = tenant.RequiredTenantId;
            var pausedChannelIds = paused.Select(broadcast => broadcast.PausedChannelId).OfType<Guid>().Distinct().ToArray();
            var orgChannels = await context.Set<WhatsAppChannel>().AsNoTracking()
                .Where(channel => channel.OrganizationId == tenantId && channel.Status != WhatsAppNumberStatus.Disconnected)
                .ToArrayAsync(ct);
            var pausedChannelsById = pausedChannelIds.Length == 0
                ? new Dictionary<Guid, WhatsAppChannel>()
                : await context.Set<WhatsAppChannel>().AsNoTracking()
                    .Where(channel => pausedChannelIds.Contains(channel.Id))
                    .ToDictionaryAsync(channel => channel.Id, ct);
            var templateMap = await TemplatesMapAsync([.. paused.Select(b => b.TemplateId).Distinct()],
                [.. orgChannels.Select(c => c.WabaId).Distinct(StringComparer.Ordinal)], ct);
            foreach (var broadcast in paused)
            {
                var pausedChannel = broadcast.PausedChannelId is { } cid && pausedChannelsById.TryGetValue(cid, out var ch) ? ch : null;
                var blocker = EvaluateBroadcastBlocker(broadcast.TemplateId, orgChannels, templateMap, nowUtc);
                var canResume = blocker is null;
                var reason = blocker?.Reason ?? broadcast.PausedReason ?? WhatsAppBroadcastPauseReason.ChannelUnavailable;
                var restrictedUntilUtc = !canResume && blocker?.Reason == WhatsAppBroadcastPauseReason.ChannelRestricted
                    && blocker.Value.Channel is { IsPermanentlyRestricted: false, RestrictedUntilUtc: { } until } && until > nowUtc
                    ? until : (DateTime?)null;
                var number = blocker?.Channel?.DisplayNumber ?? pausedChannel?.DisplayNumber;
                pauses[broadcast.Id] = new WhatsAppBroadcastPauseResponse(reason, number, canResume, restrictedUntilUtc, broadcast.PausedAtUtc);
            }
        }

        return [.. broadcasts.Select(broadcast =>
        {
            var byStatus = counts[broadcast.Id].ToDictionary(row => row.Status, row => row.Count);
            int Count(params WhatsAppRecipientStatus[] statuses) => statuses.Sum(status => byStatus.GetValueOrDefault(status));
            var sent = Math.Max(0, broadcast.Recipients - byStatus.GetValueOrDefault(WhatsAppRecipientStatus.Pending));
            return new WhatsAppBroadcastResponse(broadcast.Id, broadcast.Name, new WhatsAppReferenceResponse(broadcast.TemplateId, broadcast.TemplateName),
                [.. broadcast.Variables], new WhatsAppAudienceResponse(broadcast.AudienceKind, broadcast.AudienceTag), broadcast.Recipients, broadcast.Status,
                broadcast.ScheduledAtUtc, broadcast.SentAtUtc,
                Count(WhatsAppRecipientStatus.Delivered, WhatsAppRecipientStatus.Read, WhatsAppRecipientStatus.Replied),
                Count(WhatsAppRecipientStatus.Read, WhatsAppRecipientStatus.Replied), Count(WhatsAppRecipientStatus.Replied),
                Count(WhatsAppRecipientStatus.Unsubscribed), Count(WhatsAppRecipientStatus.Failed), Count(WhatsAppRecipientStatus.Uncertain),
                broadcast.EstimatedCost, broadcast.Version, sent, pauses.GetValueOrDefault(broadcast.Id));
        })];
    }

    private async Task<Dictionary<Guid, HashSet<string>>> TemplatesMapAsync(Guid[] templateIds, string[] wabaIds, CancellationToken ct)
    {
        if (templateIds.Length == 0 || wabaIds.Length == 0) return [];
        var tenantId = tenant.RequiredTenantId;
        var templates = await context.Set<WhatsAppTemplate>().AsNoTracking()
            .Where(template => template.TenantId == tenantId && templateIds.Contains(template.Id))
            .Select(template => new { template.Id, template.MetaName, template.MetaLanguage })
            .ToArrayAsync(ct);
        if (templates.Length == 0) return [];
        var approved = await context.Set<WhatsAppTemplateState>().AsNoTracking()
            .Where(state => wabaIds.Contains(state.WabaId) && state.Status == WhatsAppTemplateStatus.Approved)
            .Select(state => new { state.WabaId, state.MetaName, state.MetaLanguage, state.Category })
            .ToArrayAsync(ct);
        var map = new Dictionary<Guid, HashSet<string>>();
        foreach (var item in templates)
        {
            var matching = approved.Where(state => state.MetaName == item.MetaName && state.MetaLanguage == item.MetaLanguage).ToArray();
            if (matching.Length == 0 || matching.All(state => state.Category != WhatsAppTemplateCategory.Marketing))
                continue;
            map[item.Id] = new HashSet<string>(matching.Select(state => state.WabaId), StringComparer.Ordinal);
        }
        return map;
    }

    private static (WhatsAppBroadcastPauseReason Reason, WhatsAppChannel? Channel)? EvaluateBroadcastBlocker(
        Guid templateId,
        WhatsAppChannel[] channels,
        Dictionary<Guid, HashSet<string>> templateWabas,
        DateTime nowUtc)
    {
        if (!templateWabas.TryGetValue(templateId, out var wabas) || wabas.Count == 0)
            return (WhatsAppBroadcastPauseReason.ChannelUnavailable, null);
        var matching = channels.Where(channel => wabas.Contains(channel.WabaId)).ToArray();
        if (matching.Any(channel => channel.EffectiveStatus(nowUtc) == WhatsAppNumberStatus.Connected))
            return null;
        if (matching.FirstOrDefault(channel => channel.EffectiveStatus(nowUtc) == WhatsAppNumberStatus.ReconnectRequired) is { } reconnect)
            return (WhatsAppBroadcastPauseReason.ChannelReconnectRequired, reconnect);
        if (matching.FirstOrDefault(channel => channel.EffectiveStatus(nowUtc) == WhatsAppNumberStatus.Restricted) is { } restricted)
            return (WhatsAppBroadcastPauseReason.ChannelRestricted, restricted);
        if (matching.FirstOrDefault(channel => channel.EffectiveStatus(nowUtc) == WhatsAppNumberStatus.PaymentMissing) is { } payment)
            return (WhatsAppBroadcastPauseReason.ChannelPaymentMissing, payment);
        return (WhatsAppBroadcastPauseReason.ChannelUnavailable, null);
    }

    private IQueryable<WhatsAppBroadcast> Broadcasts()
    {
        var tenantId = tenant.RequiredTenantId;
        return context.Set<WhatsAppBroadcast>().AsNoTracking().Where(broadcast => broadcast.TenantId == tenantId);
    }

    private IQueryable<RecipientProjection> Recipients()
    {
        var tenantId = tenant.RequiredTenantId;
        return from recipient in context.Set<WhatsAppBroadcastRecipient>().AsNoTracking().Where(recipient => recipient.TenantId == tenantId)
               from outbox in context.OutboxMessages.AsNoTracking().Where(outbox => outbox.Id == recipient.OutboxMessageId).DefaultIfEmpty()
               from accepted in context.Set<WhatsAppMessage>().AsNoTracking()
                   .Where(accepted => accepted.EventType == "accepted" && accepted.OutboxMessageId == recipient.OutboxMessageId).DefaultIfEmpty()
               from customer in context.Set<WhatsAppCustomer>().AsNoTracking()
                   .Where(customer => customer.TenantId == tenantId && customer.Id == recipient.CustomerId).DefaultIfEmpty()
               select new RecipientProjection
               {
                   Id = recipient.Id,
                   BroadcastId = recipient.BroadcastId,
                   ContactId = recipient.CustomerId,
                   ContactName = customer == null ? null : customer.Name,
                   WaId = recipient.WaId,
                   Status = recipient.Status == WhatsAppRecipientStatus.Replied
                       || recipient.Status == WhatsAppRecipientStatus.Unsubscribed
                       || recipient.Status == WhatsAppRecipientStatus.Failed
                       || recipient.Status == WhatsAppRecipientStatus.Pending ? recipient.Status
                       : recipient.Status == WhatsAppRecipientStatus.Read
                           || (accepted != null && accepted.Status == WhatsAppMessageStatus.Read) ? WhatsAppRecipientStatus.Read
                       : recipient.Status == WhatsAppRecipientStatus.Delivered
                           || (accepted != null && accepted.Status == WhatsAppMessageStatus.Delivered) ? WhatsAppRecipientStatus.Delivered
                       : (accepted != null && accepted.Status == WhatsAppMessageStatus.Failed)
                           || (outbox != null && (outbox.Status == OutboxStatus.Failed || outbox.Status == OutboxStatus.Cancelled))
                           ? WhatsAppRecipientStatus.Failed
                       : (outbox != null && outbox.Status == OutboxStatus.Uncertain)
                           || (accepted == null && recipient.Status == WhatsAppRecipientStatus.Uncertain) ? WhatsAppRecipientStatus.Uncertain
                       : WhatsAppRecipientStatus.Sent,
                   FailureReason = recipient.FailureReason
                       ?? (outbox != null && (outbox.Status == OutboxStatus.Failed || outbox.Status == OutboxStatus.Cancelled) ? outbox.LastErrorCode : null),
                   ChangedAtUtc = recipient.Status != WhatsAppRecipientStatus.Replied
                       && recipient.Status != WhatsAppRecipientStatus.Unsubscribed
                       && recipient.Status != WhatsAppRecipientStatus.Failed
                       && recipient.Status != WhatsAppRecipientStatus.Pending
                       && recipient.Status != WhatsAppRecipientStatus.Read
                       && accepted != null && accepted.OccurredAtUtc > recipient.ChangedAtUtc
                       ? accepted.OccurredAtUtc : recipient.ChangedAtUtc,
                   SentAtUtc = recipient.SentAtUtc,
               };
    }

    private sealed class BroadcastSortRow
    {
        public WhatsAppBroadcast Broadcast { get; init; } = null!;
        public int? Delivered { get; init; }
        public int? Read { get; init; }
    }

    private sealed class ContactBroadcastRow
    {
        public Guid Id { get; init; }
        public Guid BroadcastId { get; init; }
        public string Name { get; init; } = string.Empty;
        public DateTime SentAtUtc { get; init; }
        public WhatsAppRecipientStatus Status { get; init; }
    }

    private sealed class RecipientProjection
    {
        public Guid Id { get; init; }
        public Guid BroadcastId { get; init; }
        public Guid ContactId { get; init; }
        public string? ContactName { get; init; }
        public string WaId { get; init; } = string.Empty;
        public WhatsAppRecipientStatus Status { get; init; }
        public string? FailureReason { get; init; }
        public DateTime ChangedAtUtc { get; init; }
        public DateTime? SentAtUtc { get; init; }
    }
}

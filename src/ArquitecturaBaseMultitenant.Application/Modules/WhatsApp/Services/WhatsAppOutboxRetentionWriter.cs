using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

internal sealed record WhatsAppConsolidatedOutcome(
    WhatsAppChatMessageStatus ChatStatus,
    WhatsAppRecipientStatus RecipientStatus,
    string? Wamid,
    string? FailureReason,
    DateTime OccurredAtUtc);

/// <summary>
/// Consolida el último estado conocido de los chats y difusiones al vencer el outbox en la cola (KAN-471) o antes de purgar
/// el outbox (30 días) o los mensajes de Meta (90 días), compartiendo la resolución entre Plataforma y cada organización (KAN-63).
/// </summary>
internal sealed class WhatsAppOutboxRetentionWriter(
    IWhatsAppMessageRepository messages,
    IPlatformWhatsAppChatRepository platformChats,
    IWhatsAppChatRepository chats,
    IWhatsAppBroadcastRepository broadcasts,
    IWhatsAppChannelRepository channels,
    ITenantContext tenantContext,
    WhatsAppLiveNoticeIssuer liveNotices,
    TimeProvider clock, WhatsAppFormActionSettlementWriter formNotices)
{
    internal const string WhatsAppOutboxChannel = "whatsapp";

    internal async Task ConsolidateExpiredAsync(Guid outboxMessageId, DateTime expiredAtUtc, CancellationToken ct)
    {
        if (await platformChats.GetOutboundAsync(outboxMessageId, ct) is { } platformChat
            && platformChat.ConsolidateOutbox(WhatsAppChatMessageStatus.Failed, wamid: null, OutboxMessage.ExpiredCode))
        {
            liveNotices.Platform(platformChat.ChatId);
        }

        if (tenantContext.TenantId is null)
        {
            return;
        }

        if (await chats.GetOutboundAsync(outboxMessageId, ct) is { } chatMessage
            && chatMessage.ConsolidateOutbox(WhatsAppChatMessageStatus.Failed, wamid: null, OutboxMessage.ExpiredCode))
        {
            await formNotices.ObserveChatAsync(chatMessage, ct);
            await liveNotices.OrganizationAsync([chatMessage.ChatId], ct);
        }

        if (await broadcasts.GetByOutboxMessageForUpdateAsync(outboxMessageId, ct) is { } recipient)
        {
            var nowUtc = clock.GetUtcNow().UtcDateTime;
            var changedAtUtc = expiredAtUtc > nowUtc ? nowUtc : expiredAtUtc;
            recipient.ConsolidateOutbox(WhatsAppRecipientStatus.Failed, changedAtUtc, OutboxMessage.ExpiredCode);
        }
    }

    /// <summary>
    /// El mapa de fila a organización de un lote del outbox. Desde KAN-113 una fila de una organización lleva su <c>TenantId</c>
    /// (<c>Outbox.Enqueue</c> lo toma del alcance); una sin él se ubica por el número que la aceptó (<c>accepted</c> o su estado)
    /// y, si nada la ubica, es de Plataforma: la consolida solo lo global, sin recorrer las organizaciones. Lo anterior a KAN-113
    /// no se barre: la plantilla no tiene un despliegue con filas de entonces.
    /// </summary>
    internal async Task<IReadOnlyList<OutboxRetentionOrganization>> ResolveOrganizationsFromOutboxAsync(IReadOnlyList<OutboxRetentionItem> batch,
        CancellationToken ct)
    {
        var whatsappItems = batch.Where(item => string.Equals(item.Channel, WhatsAppOutboxChannel, StringComparison.Ordinal)).ToArray();
        if (whatsappItems.Length == 0) return [];
        var itemsByOrganization = whatsappItems.Where(item => item.TenantId is not null)
            .GroupBy(item => item.TenantId!.Value)
            .ToDictionary(group => group.Key, group => group.Select(item => item.Id).ToHashSet());
        Guid[] unscopedIds = [.. whatsappItems.Where(item => item.TenantId is null).Select(item => item.Id).Distinct()];
        WhatsAppMessage[] accepted = [.. (await messages.ListDeliverySnapshotsByOutboxAsync(unscopedIds, ct))
            .Where(row => row.Kind != WhatsAppMessageKind.Authentication && row.OutboxMessageId is not null)];
        foreach (var (organizationId, rows) in await GroupByOwnerAsync(accepted, row => row.PhoneNumberId, row => row.ChannelId, ct))
        {
            if (!itemsByOrganization.TryGetValue(organizationId, out var itemIds)) itemsByOrganization.Add(organizationId, itemIds = []);
            itemIds.UnionWith(rows.Select(row => row.OutboxMessageId!.Value));
        }
        return [.. itemsByOrganization.OrderBy(pair => pair.Key)
            .Select(pair => new OutboxRetentionOrganization(pair.Key, [.. pair.Value.Order()]))];
    }

    /// <summary>El mapa de fila a organización de un lote de mensajes de Meta vencidos: lo saliente, por el número que lo envió.</summary>
    internal async Task<IReadOnlyList<WhatsAppExpiredOrganizationMessages>> ResolveOrganizationsFromMessagesAsync(
        IReadOnlyList<WhatsAppExpiredMessage> batch, CancellationToken ct)
    {
        WhatsAppExpiredMessage[] outbound = [.. batch.Where(row => row.OutboxMessageId is not null)];
        var rowsByOrganization = await GroupByOwnerAsync(outbound, row => row.PhoneNumberId, row => row.ChannelId, ct);
        return [.. rowsByOrganization.OrderBy(pair => pair.Key)
            .Select(pair => new WhatsAppExpiredOrganizationMessages(pair.Key, [.. pair.Value.Select(row => row.Id)],
                [.. pair.Value.Select(row => row.OutboxMessageId!.Value).Distinct()]))];
    }

    /// <summary>
    /// Las filas de cada organización dueña del canal o del número de Meta de cada una (también uno desconectado: un número que
    /// pasó de una organización a otra cuenta para las dos, y cada una consolida lo suyo).
    /// </summary>
    private async Task<Dictionary<Guid, List<T>>> GroupByOwnerAsync<T>(IReadOnlyList<T> rows, Func<T, string> phoneNumberId,
        Func<T, Guid?> channelId, CancellationToken ct)
    {
        var rowsByOrganization = new Dictionary<Guid, List<T>>();
        if (rows.Count == 0) return rowsByOrganization;
        var owners = await channels.ListOrganizationChannelsAsync([.. rows.Select(phoneNumberId).Distinct(StringComparer.Ordinal)],
            [.. rows.Select(channelId).OfType<Guid>().Distinct()], ct);
        foreach (var row in rows)
        {
            var (phone, channel) = (phoneNumberId(row), channelId(row));
            foreach (var organizationId in owners
                .Where(owner => owner.ChannelId == channel || string.Equals(owner.PhoneNumberId, phone, StringComparison.Ordinal))
                .Select(owner => owner.OrganizationId).Distinct())
            {
                if (!rowsByOrganization.TryGetValue(organizationId, out var owned)) rowsByOrganization.Add(organizationId, owned = []);
                owned.Add(row);
            }
        }
        return rowsByOrganization;
    }

    internal Task ConsolidateGlobalOutboxAsync(IReadOnlyList<OutboxRetentionItem> batch, CancellationToken ct) =>
        ConsolidatePlatformOutcomesAsync(FilterOutboxMap(batch), ct);

    internal Task ConsolidateOrganizationOutboxAsync(IReadOnlyList<OutboxRetentionItem> batch, CancellationToken ct) =>
        ConsolidateOrganizationOutcomesAsync(FilterOutboxMap(batch), ct);

    internal Task ConsolidatePlatformFromMessagesAsync(IReadOnlyCollection<Guid> outboxMessageIds, CancellationToken ct) =>
        ConsolidatePlatformOutcomesAsync(NullOutboxMap(outboxMessageIds), ct);

    internal Task ConsolidateOrganizationFromMessagesAsync(IReadOnlyCollection<Guid> outboxMessageIds, CancellationToken ct) =>
        ConsolidateOrganizationOutcomesAsync(NullOutboxMap(outboxMessageIds), ct);

    private static Dictionary<Guid, OutboxRetentionItem?> FilterOutboxMap(IReadOnlyList<OutboxRetentionItem> batch) =>
        batch.Where(item => string.Equals(item.Channel, WhatsAppOutboxChannel, StringComparison.Ordinal))
            .GroupBy(item => item.Id)
            .ToDictionary(group => group.Key, group => (OutboxRetentionItem?)group.First());

    private static Dictionary<Guid, OutboxRetentionItem?> NullOutboxMap(IReadOnlyCollection<Guid> outboxMessageIds) =>
        outboxMessageIds.Distinct().ToDictionary(id => id, _ => (OutboxRetentionItem?)null);

    private async Task ConsolidatePlatformOutcomesAsync(Dictionary<Guid, OutboxRetentionItem?> outboxById, CancellationToken ct)
    {
        if (outboxById.Count == 0) return;
        var outcomes = await BuildOutcomesAsync(outboxById, ct);
        if (outcomes.Count == 0) return;
        ApplyToChatMessages(await platformChats.ListOutboundByOutboxIdsAsync([.. outcomes.Keys], ct), outcomes);
    }

    private async Task ConsolidateOrganizationOutcomesAsync(Dictionary<Guid, OutboxRetentionItem?> outboxById, CancellationToken ct)
    {
        if (outboxById.Count == 0) return;
        var outcomes = await BuildOutcomesAsync(outboxById, ct);
        if (outcomes.Count == 0) return;
        var keys = outcomes.Keys.ToArray();
        ApplyToChatMessages(await chats.ListOutboundByOutboxIdsAsync(keys, ct), outcomes);
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        foreach (var recipient in await broadcasts.ListByOutboxMessagesAsync(keys, ct))
        {
            if (recipient.OutboxMessageId is not { } outboxId || !outcomes.TryGetValue(outboxId, out var outcome)) continue;
            var changedAtUtc = outcome.OccurredAtUtc > nowUtc ? nowUtc : outcome.OccurredAtUtc;
            recipient.ConsolidateOutbox(outcome.RecipientStatus, changedAtUtc, outcome.FailureReason);
        }
    }

    private async Task<Dictionary<Guid, WhatsAppConsolidatedOutcome>> BuildOutcomesAsync(
        Dictionary<Guid, OutboxRetentionItem?> outboxById, CancellationToken ct)
    {
        var snapshots = await messages.ListDeliverySnapshotsByOutboxAsync([.. outboxById.Keys], ct);
        var byOutbox = snapshots.Where(row => row.OutboxMessageId is not null)
            .GroupBy(row => row.OutboxMessageId!.Value)
            .ToDictionary(group => group.Key, group => (IReadOnlyList<WhatsAppMessage>)[.. group]);
        var outcomes = new Dictionary<Guid, WhatsAppConsolidatedOutcome>(outboxById.Count);
        foreach (var (outboxId, outbox) in outboxById)
        {
            byOutbox.TryGetValue(outboxId, out var deliveries);
            if (ResolveOutcome(deliveries ?? [], outbox) is { } resolved)
                outcomes[outboxId] = resolved;
        }
        return outcomes;
    }

    private static WhatsAppConsolidatedOutcome? ResolveOutcome(IReadOnlyList<WhatsAppMessage> deliveries, OutboxRetentionItem? outbox)
    {
        var bestScore = -1;
        WhatsAppMessage? bestRow = null;
        string? wamid = null;
        string? deliveryFailureReason = null;
        foreach (var row in deliveries)
        {
            wamid ??= row.Wamid;
            if (row.FailureReason is not null) deliveryFailureReason ??= row.FailureReason;
            var score = DeliveryScore(row);
            if (score > bestScore || (score == bestScore && bestRow is not null && row.OccurredAtUtc > bestRow.OccurredAtUtc))
            {
                bestScore = score;
                bestRow = row;
            }
        }
        if (bestScore >= 0 && bestRow is not null)
        {
            return bestScore switch
            {
                3 => new(WhatsAppChatMessageStatus.Read, WhatsAppRecipientStatus.Read, wamid, null, bestRow.OccurredAtUtc),
                2 => new(WhatsAppChatMessageStatus.Delivered, WhatsAppRecipientStatus.Delivered, wamid, null, bestRow.OccurredAtUtc),
                1 => new(WhatsAppChatMessageStatus.Failed, WhatsAppRecipientStatus.Failed, wamid,
                    deliveryFailureReason ?? outbox?.LastErrorCode ?? WhatsAppSendFailures.Rejected, bestRow.OccurredAtUtc),
                _ => new(WhatsAppChatMessageStatus.Sent, WhatsAppRecipientStatus.Sent, wamid, null, bestRow.OccurredAtUtc),
            };
        }
        if (outbox is null) return null;
        return outbox.Status switch
        {
            OutboxStatus.Sent => new(WhatsAppChatMessageStatus.Sent, WhatsAppRecipientStatus.Sent, null, null, outbox.SentOrCreatedAtUtc),
            OutboxStatus.Failed or OutboxStatus.Cancelled => new(WhatsAppChatMessageStatus.Failed, WhatsAppRecipientStatus.Failed,
                null, outbox.LastErrorCode, outbox.SentOrCreatedAtUtc),
            OutboxStatus.Uncertain => new(WhatsAppChatMessageStatus.Uncertain, WhatsAppRecipientStatus.Uncertain, null, null, outbox.SentOrCreatedAtUtc),
            _ => null,
        };
    }

    private static int DeliveryScore(WhatsAppMessage row)
    {
        if (row.EventType == WhatsAppMessage.DeliveryReadEventType || row.Status == WhatsAppMessageStatus.Read) return 3;
        if (row.EventType == WhatsAppMessage.DeliveryDeliveredEventType || row.Status == WhatsAppMessageStatus.Delivered) return 2;
        if (row.EventType == WhatsAppMessage.DeliveryFailureEventType || row.Status == WhatsAppMessageStatus.Failed) return 1;
        return row.EventType == "accepted" ? 0 : -1;
    }

    private static void ApplyToChatMessages(IEnumerable<WhatsAppChatMessageBase> targetMessages,
        Dictionary<Guid, WhatsAppConsolidatedOutcome> outcomes)
    {
        foreach (var chatMessage in targetMessages)
        {
            if (chatMessage.OutboxMessageId is not { } outboxId || !outcomes.TryGetValue(outboxId, out var outcome)) continue;
            chatMessage.ConsolidateOutbox(outcome.ChatStatus, outcome.Wamid, outcome.FailureReason);
        }
    }
}

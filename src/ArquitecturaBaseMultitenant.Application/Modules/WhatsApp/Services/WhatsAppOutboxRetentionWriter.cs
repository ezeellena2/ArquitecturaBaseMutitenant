using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

internal static class WhatsAppDeliveryMapping
{
    internal static WhatsAppChatMessageStatus ToChatStatus(WhatsAppMessageStatus status) => status switch
    {
        WhatsAppMessageStatus.Read => WhatsAppChatMessageStatus.Read,
        WhatsAppMessageStatus.Delivered => WhatsAppChatMessageStatus.Delivered,
        WhatsAppMessageStatus.Failed => WhatsAppChatMessageStatus.Failed,
        WhatsAppMessageStatus.Sent => WhatsAppChatMessageStatus.Sent,
        _ => WhatsAppChatMessageStatus.Pending,
    };

    internal static WhatsAppRecipientStatus ToRecipientStatus(WhatsAppMessageStatus status) => status switch
    {
        WhatsAppMessageStatus.Read => WhatsAppRecipientStatus.Read,
        WhatsAppMessageStatus.Delivered => WhatsAppRecipientStatus.Delivered,
        WhatsAppMessageStatus.Failed => WhatsAppRecipientStatus.Failed,
        _ => WhatsAppRecipientStatus.Sent,
    };

    internal static string ToQueuedEventType(WhatsAppMessageStatus status) => status switch
    {
        WhatsAppMessageStatus.Delivered => WhatsAppMessage.DeliveryDeliveredEventType,
        WhatsAppMessageStatus.Read => WhatsAppMessage.DeliveryReadEventType,
        WhatsAppMessageStatus.Failed => WhatsAppMessage.DeliveryFailureEventType,
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, "Unsupported queued delivery status."),
    };
}

internal sealed record WhatsAppConsolidatedOutcome(
    WhatsAppChatMessageStatus ChatStatus,
    WhatsAppRecipientStatus RecipientStatus,
    string? Wamid,
    string? FailureReason,
    DateTime OccurredAtUtc);

/// <summary>
/// Consolida el último estado conocido de los chats y difusiones antes de purgar el outbox (30 días) o los
/// mensajes de Meta (90 días), compartiendo la resolución entre Plataforma y cada organización (KAN-63).
/// </summary>
internal sealed class WhatsAppOutboxRetentionWriter(
    IWhatsAppMessageRepository messages,
    IPlatformWhatsAppChatRepository platformChats,
    IWhatsAppChatRepository chats,
    IWhatsAppBroadcastRepository broadcasts,
    IWhatsAppChannelRepository channels,
    TimeProvider clock)
{
    internal const string WhatsAppOutboxChannel = "whatsapp";

    internal async Task<IReadOnlyList<Guid>> ResolveOrganizationIdsFromOutboxAsync(IReadOnlyList<OutboxRetentionItem> batch,
        CancellationToken ct)
    {
        var whatsappItems = batch.Where(item => string.Equals(item.Channel, WhatsAppOutboxChannel, StringComparison.Ordinal)).ToArray();
        if (whatsappItems.Length == 0) return [];
        var organizations = whatsappItems.Where(item => item.TenantId is not null).Select(item => item.TenantId!.Value).ToHashSet();
        Guid[] unscopedIds = [.. whatsappItems.Where(item => item.TenantId is null).Select(item => item.Id).Distinct()];
        if (unscopedIds.Length > 0)
        {
            var deliveryRows = await messages.ListDeliverySnapshotsByOutboxAsync(unscopedIds, ct);
            var nonAuthDeliveries = deliveryRows.Where(row => row.Kind != WhatsAppMessageKind.Authentication).ToArray();
            var platformChatOutboxIds = (await platformChats.ListOutboundByOutboxIdsAsync(unscopedIds, ct))
                .Where(row => row.OutboxMessageId is not null).Select(row => row.OutboxMessageId!.Value).ToHashSet();
            var authOutboxIds = deliveryRows.Where(row => row.Kind == WhatsAppMessageKind.Authentication && row.OutboxMessageId is not null)
                .Select(row => row.OutboxMessageId!.Value).ToHashSet();
            var matchedIds = nonAuthDeliveries.Where(row => row.OutboxMessageId is not null).Select(row => row.OutboxMessageId!.Value)
                .Concat(platformChatOutboxIds).Concat(authOutboxIds).ToHashSet();
            var includeAllOrgs = unscopedIds.Any(id => !matchedIds.Contains(id));
            string[] phoneIds = [.. nonAuthDeliveries.Select(row => row.PhoneNumberId).Distinct()];
            Guid[] channelIds = [.. nonAuthDeliveries.Where(row => row.ChannelId is not null).Select(row => row.ChannelId!.Value).Distinct()];
            if (phoneIds.Length > 0 || channelIds.Length > 0 || includeAllOrgs)
            {
                foreach (var orgId in await channels.ListOrganizationIdsAsync(phoneIds, channelIds, includeAllOrgs, ct))
                    organizations.Add(orgId);
            }
        }
        return [.. organizations.OrderBy(id => id)];
    }

    internal async Task<IReadOnlyList<Guid>> ResolveOrganizationIdsFromMessagesAsync(IReadOnlyList<WhatsAppExpiredMessage> batch,
        CancellationToken ct)
    {
        var outbound = batch.Where(row => row.OutboxMessageId is not null).ToArray();
        if (outbound.Length == 0) return [];
        string[] phoneIds = [.. outbound.Select(row => row.PhoneNumberId).Distinct()];
        Guid[] channelIds = [.. outbound.Where(row => row.ChannelId is not null).Select(row => row.ChannelId!.Value).Distinct()];
        return await channels.ListOrganizationIdsAsync(phoneIds, channelIds, includeAllWithOrganization: false, ct);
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

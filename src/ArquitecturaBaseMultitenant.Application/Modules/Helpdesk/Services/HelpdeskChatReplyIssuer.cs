using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Domain.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>En la transacción de entrada solo se encolan las referencias al paso. Sin cuerpo ni destino telefónico.</summary>
internal sealed class HelpdeskChatReplyIssuer(IOutbox outbox, IOutboxValidityPolicy validity, TimeProvider clock)
{
    internal async Task EnqueueAsync(ServiceRequestInput input, DateTime? expiresAtUtc, CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var windowEnd = input.OccurredAtUtc.AddHours(24);
        var limit = expiresAtUtc is { } expiry && expiry < windowEnd ? expiry : windowEnd;
        var deadline = await validity.ResolveDeadlineUtcAsync(OutboxValidityCategory.BotAutoReply, now, ct, capAtUtc: limit);
        ct.ThrowIfCancellationRequested();
        var key = new ServiceRequestReplyKey(input.ChatId, input.MessageId);
        outbox.Enqueue(ServiceRequestReplyKey.Channel, JsonSerializer.Serialize(key), input.UserId,
            new OutboxEnqueueOptions(Destination: input.ChatId.ToString("N"), Priority: OutboxPriority.Reply,
                DiscardAfterUtc: deadline)
            { SuppressAmbientTenant = true });
    }
}

using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Agenda en el outbox transaccional de Wolverine el disparo puntual de una difusión a su <c>ScheduledAtUtc</c> (o de
/// inmediato si ya le toca salir o se reanudó, KAN-440).
/// </summary>
internal sealed class WhatsAppBroadcastTriggerIssuer(
    ITenantContext tenantContext,
    IMessageQueue messageQueue,
    TimeProvider clock)
{
    public async Task ScheduleAsync(WhatsAppBroadcast broadcast, CancellationToken ct, bool immediate = false)
    {
        var message = new TriggerWhatsAppBroadcast(tenantContext.RequiredTenantId, broadcast.Id, broadcast.ScheduleRevision);
        await ScheduleAtAsync(message, immediate ? null : broadcast.ScheduledAtUtc, ct);
        if (broadcast.EffectiveSendUntilUtc is { } close)
            await ScheduleAtAsync(message with { Closing = true }, close, ct);
    }

    public Task ScheduleAtAsync(TriggerWhatsAppBroadcast message, DateTime? scheduledAtUtc, CancellationToken ct)
    {
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        return scheduledAtUtc is { } dueAtUtc && dueAtUtc > nowUtc
            ? messageQueue.SendAsync(message, dueAtUtc - nowUtc, ct)
            : messageQueue.SendAsync(message, ct);
    }
}

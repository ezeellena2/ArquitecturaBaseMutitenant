using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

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
    public Task ScheduleAsync(Guid broadcastId, DateTime? scheduledAtUtc, CancellationToken ct)
    {
        if (tenantContext.TenantId is not { } tenantId || tenantId == Guid.Empty)
        {
            return Task.CompletedTask;
        }

        var message = new TriggerWhatsAppBroadcast(tenantId, broadcastId);
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        return scheduledAtUtc is { } dueAtUtc && dueAtUtc > nowUtc
            ? messageQueue.SendAsync(message, dueAtUtc - nowUtc, ct)
            : messageQueue.SendAsync(message, ct);
    }
}

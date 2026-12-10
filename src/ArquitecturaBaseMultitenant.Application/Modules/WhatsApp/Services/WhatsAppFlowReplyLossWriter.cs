using ArquitecturaBaseMultitenant.Application.Configuration.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>Ubica al destinatario existente de un 131052 y agenda revisar su pérdida dentro del commit del recibo.</summary>
internal sealed class WhatsAppFlowReplyLossWriter(
    IWhatsAppContactRepository contacts,
    WhatsAppModulePolicy module,
    IMessageQueue queue,
    IOptions<OutboxOptions> outbox)
{
    internal async Task<Guid?> FindContactIdAsync(WhatsAppWebhookStatus status, WhatsAppChannel channel, CancellationToken ct)
    {
        if (!status.IsLostReplyCandidate || channel.OrganizationId is not { } organizationId
            || !await module.IsEnabledAsync(organizationId, ct)) return null;
        return (await contacts.GetAsync(status.RecipientWaId!, ct))?.Id;
    }

    internal Task ScheduleAsync(Guid organizationId, Guid receiptMessageId, CancellationToken ct)
    {
        // La aceptación puede llegar después del failed. Esperar el envío más la confirmación antes de revisar su wamid.
        var options = outbox.Value;
        var delay = options.DeliveryTimeoutFor("whatsapp") + TimeSpan.FromSeconds(options.CompletionTimeoutSeconds + 1);
        return queue.SendAsync(new ResendLostFlowReply(organizationId, receiptMessageId), delay, ct);
    }
}

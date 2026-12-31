using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>Conserva el recibo del número de Plataforma para reconocer citas sin repetir el envío.</summary>
internal sealed class WhatsAppServiceNoticeObserver(WhatsAppDeliveryObserver observer) : IOutboxDeliveryObserver
{
    public string Key => WhatsAppServiceNoticeReply.Channel;
    public Task RecordAcceptedAsync(Guid messageId, OutboxDeliveryReceipt receipt, DateTime acceptedAtUtc, CancellationToken cancellationToken) =>
        observer.RecordAcceptedAsync(messageId, receipt, acceptedAtUtc, cancellationToken);

    public Task RecordRejectedAsync(Guid messageId, OutboxDeliveryReceipt receipt, DateTime rejectedAtUtc, CancellationToken cancellationToken) =>
        observer.RecordRejectedAsync(messageId, receipt, rejectedAtUtc, cancellationToken);
}

using ArquitecturaBaseMultitenant.Application.Models.Messaging;
namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
/// <summary>Extensión opcional del transporte para conservar una aceptación o un código de falla seguro.</summary>
public interface IChannelReceiptSender : IChannelSender
{
    Task<OutboxDeliveryReceipt> SendWithReceiptAsync(string payload, CancellationToken cancellationToken);

    /// <summary>El dispatcher aporta la organización persistida en la fila, incluso si el payload está vacío de contexto.</summary>
    Task<OutboxDeliveryReceipt> SendWithReceiptAsync(string payload, Guid? organizationId, CancellationToken cancellationToken) =>
        SendWithReceiptAsync(payload, cancellationToken);

    /// <summary>El mensaje persistido permite al canal correlacionar su intento con un efecto propio.</summary>
    Task<OutboxDeliveryReceipt> SendWithReceiptAsync(string payload, Guid? organizationId, Guid messageId, CancellationToken cancellationToken) =>
        SendWithReceiptAsync(payload, organizationId, cancellationToken);

    /// <summary>La reserva distingue dos intentos sobre un mismo mensaje. Los demás transportes conservan su contrato.</summary>
    Task<OutboxDeliveryReceipt> SendWithReceiptAsync(string payload, Guid? organizationId, Guid messageId, Guid leaseId,
        CancellationToken cancellationToken) => SendWithReceiptAsync(payload, organizationId, messageId, cancellationToken);
}

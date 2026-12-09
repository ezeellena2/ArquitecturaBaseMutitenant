using ArquitecturaBaseMultitenant.Application.Models.Messaging;
namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
/// <summary>Registra metadatos del proveedor en la UoW de confirmación, sin enviar ni abrir otro límite.</summary>
public interface IOutboxDeliveryObserver
{
    string Key { get; }
    /// <summary>El canal necesita observar el asentamiento ya confirmado, en el alcance de la fila.</summary>
    bool ObservesSettlements => false;
    Task RecordSettlementAsync(Guid messageId, CancellationToken cancellationToken) => Task.CompletedTask;

    Task RecordAcceptedAsync(Guid messageId, OutboxDeliveryReceipt receipt, DateTime acceptedAtUtc,
        CancellationToken cancellationToken);
    Task RecordRejectedAsync(Guid messageId, OutboxDeliveryReceipt receipt, DateTime rejectedAtUtc,
        CancellationToken cancellationToken) => Task.CompletedTask;
    Task RecordExpiredAsync(Guid messageId, DateTime expiredAtUtc,
        CancellationToken cancellationToken) => Task.CompletedTask;
}

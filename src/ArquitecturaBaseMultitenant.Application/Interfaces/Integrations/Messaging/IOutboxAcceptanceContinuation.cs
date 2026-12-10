using ArquitecturaBaseMultitenant.Application.Models.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;

/// <summary>
/// Un canal puede diferir un segundo efecto durable hasta la aceptación del primero. Se registra en la UoW de confirmación;
/// el payload original ya descifrado por el transporte vive solo en memoria y nunca forma parte del recibo.
/// </summary>
public interface IOutboxAcceptanceContinuation
{
    string Key { get; }

    Task EnqueueAsync(OutboxDispatchClaim claim, string originalPayload, OutboxDeliveryReceipt receipt, DateTime acceptedAtUtc,
        CancellationToken ct);
}

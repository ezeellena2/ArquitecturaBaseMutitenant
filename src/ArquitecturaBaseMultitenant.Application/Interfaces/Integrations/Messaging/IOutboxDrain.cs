namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;

/// <summary>
/// Puerto del drenaje de <c>OutboxMessages</c> despertado por señal o rescate (ADR 0076, KAN-401 y KAN-422).
/// </summary>
public interface IOutboxDrain
{
    /// <summary>Drena en segundo plano cuando <c>Messaging:Outbox:DrainInBackground</c> está activo; si no, no hace nada.</summary>
    Task DrainBackgroundAsync(CancellationToken cancellationToken);

    /// <summary>Ejecuta una pasada de drenaje coordinada por la compuerta de la réplica, aunque el fondo esté apagado.</summary>
    Task DrainAsync(CancellationToken cancellationToken);

    /// <summary>Procesa como máximo un mensaje para los emisores indicados, en su propio alcance transaccional.</summary>
    Task<int> ProcessOnceAsync(IReadOnlyCollection<IChannelSender> senders, CancellationToken cancellationToken);
}

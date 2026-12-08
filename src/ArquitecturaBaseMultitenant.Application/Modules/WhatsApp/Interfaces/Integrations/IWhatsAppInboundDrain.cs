namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;

/// <summary>
/// Puerto del drenaje de la cola durable de entrada de WhatsApp despertado por señal o rescate (ADR 0076, KAN-423).
/// </summary>
public interface IWhatsAppInboundDrain
{
    /// <summary>Drena en segundo plano cuando <c>WhatsApp:ProcessInboundInBackground</c> está activo; si no, no hace nada.</summary>
    Task DrainBackgroundAsync(CancellationToken cancellationToken);

    /// <summary>Ejecuta una pasada de drenaje coordinada por la compuerta de la réplica y la guarda del anillo.</summary>
    Task DrainAsync(CancellationToken cancellationToken);

    /// <summary>Drena lotes pendientes acotados para invocaciones directas.</summary>
    Task<int> ProcessPendingAsync(CancellationToken cancellationToken);
}

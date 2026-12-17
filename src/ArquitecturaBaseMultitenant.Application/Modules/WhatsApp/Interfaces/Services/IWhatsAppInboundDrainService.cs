using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;

/// <summary>
/// Consumidor y emisor de la señal <see cref="DrainWhatsAppInbound"/> que despierta el drenaje de la cola de entrada de
/// WhatsApp (ADR 0076, KAN-423).
/// </summary>
public interface IWhatsAppInboundDrainService : IQueuedMessageConsumer<DrainWhatsAppInbound>
{
    /// <summary>Encola una señal <see cref="DrainWhatsAppInbound"/> en su propia unidad de trabajo.</summary>
    Task<Result> EnqueueSignalAsync(TimeSpan delay, CancellationToken cancellationToken);
}

using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;

/// <summary>
/// Consume los avisos de las difusiones: el de una campaña a su hora (KAN-440), el que mira todas las de una organización y el de Plataforma
/// que los reparte (trabajo 12).
/// </summary>
public interface IWhatsAppBroadcastTriggerService : IQueuedMessageConsumer<TriggerWhatsAppBroadcast>,
    IQueuedMessageConsumer<CheckWhatsAppBroadcasts>, IQueuedMessageConsumer<RecheckWhatsAppBroadcasts>
{
    /// <summary>
    /// La cola frenó un mensaje de la organización del alcance: pide mirarla en unos segundos, para sacar todo lo que tampoco puede salir.
    /// </summary>
    Task<Result> RequestReviewAsync(CancellationToken cancellationToken);

    /// <summary>Al arrancar una copia o al volver RabbitMQ: retoma lo que quedó sin aviso en cada organización con difusiones abiertas.</summary>
    Task<Result> RequestRecoveryAsync(CancellationToken cancellationToken);
}

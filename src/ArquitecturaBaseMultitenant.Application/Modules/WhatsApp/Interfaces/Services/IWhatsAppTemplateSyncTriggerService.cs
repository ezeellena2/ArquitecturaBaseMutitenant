using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;

/// <summary>Consume el pedido de sincronizar las plantillas de una organización o de Plataforma (KAN-703).</summary>
public interface IWhatsAppTemplateSyncTriggerService : IQueuedMessageConsumer<SyncWhatsAppTemplates>
{
    /// <summary>
    /// Deja en la cola la cuenta de ese número, de la organización del alcance o de Plataforma: la pide la pasada diaria cuando la toma una
    /// copia que no puede hacerla.
    /// </summary>
    Task<Result> RequestAsync(Guid channelId, CancellationToken cancellationToken);
}

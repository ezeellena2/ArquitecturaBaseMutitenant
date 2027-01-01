using ArquitecturaBaseMultitenant.Application.Models.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;

/// <summary>Contacto verificado de la conversación de Plataforma sin exponer el teléfono al módulo receptor.</summary>
public interface IServiceRequestContactReader
{
    Task<ServiceRequestContactRow?> ReadAsync(Guid channelId, Guid chatId, CancellationToken ct);
}

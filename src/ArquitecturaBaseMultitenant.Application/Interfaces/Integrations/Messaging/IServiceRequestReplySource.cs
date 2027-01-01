using ArquitecturaBaseMultitenant.Application.Models.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;

/// <summary>Construye una sola respuesta al intento reservado fuera de la transacción de entrada.</summary>
public interface IServiceRequestReplySource
{
    Task<ServiceRequestReply?> PrepareAsync(ServiceRequestReplyKey key, ServiceRequestContact contact,
        string language, CancellationToken ct);

    Task<bool> IsCurrentAsync(ServiceRequestReply reply, CancellationToken ct);
}

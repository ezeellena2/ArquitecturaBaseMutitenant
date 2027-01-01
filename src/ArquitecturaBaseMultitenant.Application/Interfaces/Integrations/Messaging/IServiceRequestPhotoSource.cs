using ArquitecturaBaseMultitenant.Application.Models.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;

/// <summary>Solo recibe referencias del borrador protegido. No publica fotos en la conversación de atención.</summary>
public interface IServiceRequestPhotoSource
{
    Task<ServiceRequestPhoto?> DownloadAsync(Guid channelId, string mediaId, string mediaType, string? sha256,
        CancellationToken ct);
}

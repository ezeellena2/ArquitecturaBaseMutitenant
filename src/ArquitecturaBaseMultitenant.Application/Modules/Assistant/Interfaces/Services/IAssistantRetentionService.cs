using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;

/// <summary>
/// Lo que el Asistente borra: por antigüedad, una vez por día, y los archivos que se soltaron, apenas se confirma el borrado
/// (<see cref="DeleteReleasedAssistantFiles"/>).
/// </summary>
public interface IAssistantRetentionService : IQueuedMessageConsumer<DeleteReleasedAssistantFiles>
{
    Task<Result<int>> PurgeAsync(AssistantConversationRetentionRow candidate, DateTime cutoffUtc, CancellationToken ct);
    /// <summary>Si en el alcance activo quedan archivos soltados sin borrar, vuelve a pedirlo.</summary>
    Task<Result> RequestReleasedFilesAsync(CancellationToken ct);
    /// <summary>Borra una grabación que nadie usó en una consulta y suelta su archivo; 0 si una consulta la tomó o ya no está.</summary>
    Task<Result<int>> PurgeUnboundAudioAsync(Guid requestId, DateTime beforeUtc, CancellationToken ct);
    /// <summary>Borra un adjunto que quedó sin mensaje y deja su archivo en la limpieza; 0 si un mensaje lo ató o ya no está.</summary>
    Task<Result<int>> PurgeUnboundAttachmentAsync(AssistantUnboundAttachmentRetentionRow candidate, CancellationToken ct);
}

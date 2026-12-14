using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;

/// <summary>
/// Transcribe los audios del chat como trabajo del turno de cada organización, en su propia cola (ADR 0080, KAN-706), y
/// atiende el sobre por audio que todavía publica la versión anterior durante un despliegue (0060).
/// </summary>
public interface IWhatsAppChatAudioService : IQueuedMessageConsumer<TranscribeWhatsAppChatAudio>,
    IOrganizationTurnWork<TranscribeWhatsAppChatAudios>
{
    /// <summary>El rescate: encola el turno del alcance activo si no tiene otro vigente.</summary>
    Task<Result> ResumeTurnAsync(CancellationToken ct);
}

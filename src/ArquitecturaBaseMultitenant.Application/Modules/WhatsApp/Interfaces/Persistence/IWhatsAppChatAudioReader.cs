namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;

public sealed record WhatsAppChatAudioSourceRow(Guid ChannelId, Guid OperationId, Guid? FileId);

public interface IWhatsAppChatAudioReader
{
    Task<WhatsAppChatAudioSourceRow?> FindForTranscriptionAsync(Guid chatId, Guid messageId, DateTime beforeUtc, CancellationToken ct);
    Task<bool> IsLatestInboundAsync(Guid chatId, Guid messageId, CancellationToken ct);
    /// <summary>La conversación de un mensaje de la organización; null si ya no existe.</summary>
    Task<Guid?> FindChatIdAsync(Guid messageId, CancellationToken ct);
}

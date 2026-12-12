using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;

public sealed record WhatsAppChatAudioSource(Guid ChannelId, Guid OperationId, Guid? FileId);

public interface IWhatsAppChatAudioReader
{
    Task<WhatsAppChatAudioSource?> FindForTranscriptionAsync(Guid chatId, Guid messageId, DateTime beforeUtc, CancellationToken ct);
    Task<WhatsAppChatMessage?> GetMessageForUpdateAsync(Guid chatId, Guid messageId, CancellationToken ct);
    Task<bool> IsLatestInboundAsync(Guid chatId, Guid messageId, CancellationToken ct);
}

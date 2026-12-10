using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;

public interface IWhatsAppChatUploadReader
{
    Task<bool> ExistsAsync(WhatsAppInbox? inbox, Guid chatId, CancellationToken ct);
    Task<WhatsAppChatUploadTarget?> FindAsync(bool platform, Guid messageId, CancellationToken ct);
}

public sealed record WhatsAppChatUploadTarget(WhatsAppInbox? Inbox);

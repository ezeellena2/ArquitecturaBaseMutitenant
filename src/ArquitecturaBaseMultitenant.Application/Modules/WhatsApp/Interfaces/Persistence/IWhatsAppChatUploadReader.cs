using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;

public interface IWhatsAppChatUploadReader
{
    Task<bool> ExistsAsync(WhatsAppInbox? inbox, Guid chatId, CancellationToken ct);
    Task<WhatsAppChatUploadRow?> FindAsync(bool platform, Guid messageId, CancellationToken ct);
}

public sealed record WhatsAppChatUploadRow(WhatsAppInbox? Inbox);

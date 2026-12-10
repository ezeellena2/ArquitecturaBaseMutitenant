using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;

public interface IWhatsAppChatFileReader
{
    Task<Guid?> FindChannelAsync(WhatsAppInbox? inbox, Guid chatId, CancellationToken ct);
    Task<WhatsAppInbox?> FindLinkedBusinessInboxAsync(StoredFileReadTarget target, CancellationToken ct);
    Task<bool> ExistsPlatformLinkAsync(StoredFileReadTarget target, CancellationToken ct);
}

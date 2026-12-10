using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Persistence;

internal sealed class WhatsAppChatUploadReader(ApplicationDbContext context) : IWhatsAppChatUploadReader
{
    public Task<bool> ExistsAsync(WhatsAppInbox? inbox, Guid chatId, CancellationToken ct) =>
        inbox is { } box
            ? context.Set<WhatsAppChat>().AnyAsync(chat => chat.Id == chatId && chat.Inbox == box, ct)
            : context.Set<PlatformWhatsAppChat>().AnyAsync(chat => chat.Id == chatId, ct);

    public Task<WhatsAppChatUploadTarget?> FindAsync(bool platform, Guid messageId, CancellationToken ct) =>
        platform
            ? (from file in context.Set<PlatformWhatsAppChatFile>()
               where file.MessageId == messageId
               select new WhatsAppChatUploadTarget(null)).SingleOrDefaultAsync(ct)
            : (from file in context.Set<WhatsAppChatFile>()
               join chat in context.Set<WhatsAppChat>() on file.ChatId equals chat.Id
               where file.MessageId == messageId
               select new WhatsAppChatUploadTarget(chat.Inbox)).SingleOrDefaultAsync(ct);
}

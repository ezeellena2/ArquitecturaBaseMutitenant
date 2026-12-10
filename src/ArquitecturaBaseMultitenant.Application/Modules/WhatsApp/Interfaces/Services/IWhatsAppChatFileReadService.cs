using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;

public interface IWhatsAppChatFileReadService
{
    Task<Result<StoredFileResponse>> OpenAsync(WhatsAppInbox? inbox, Guid chatId, Guid fileId, StoredFileVariant variant,
        CancellationToken ct);
}

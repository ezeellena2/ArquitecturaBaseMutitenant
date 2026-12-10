using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;

/// <summary>Opera exclusivamente sobre la tabla de adjuntos del alcance activo.</summary>
public interface IWhatsAppChatFileRepository
{
    void Add(WhatsAppChatFileBase link);
    Task<WhatsAppChatMediaSource?> FindMediaAsync(Guid chatId, Guid messageId, CancellationToken ct);
    Task<WhatsAppChatFileBase?> FindForUpdateAsync(Guid chatId, Guid messageId, CancellationToken ct);
    void PersistClearedFileName(WhatsAppChatFileBase file);
    Task<(int Count, IReadOnlyList<Guid> FileIds)> RemoveExpiredAsync(DateTime beforeUtc, int limit, CancellationToken ct);
}

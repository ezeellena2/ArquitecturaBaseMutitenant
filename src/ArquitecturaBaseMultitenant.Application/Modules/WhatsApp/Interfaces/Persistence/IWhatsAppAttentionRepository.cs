using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;

public interface IWhatsAppAttentionRepository : IWhatsAppAttentionReader
{
    Task<IReadOnlyList<WhatsAppInboxAttention>> ListAsync(CancellationToken ct);
    Task<WhatsAppInboxAttention?> FindAsync(WhatsAppInbox inbox, CancellationToken ct);
    Task<IReadOnlyList<WhatsAppInboxAttention>> ListForUpdateAsync(CancellationToken ct);
    Task ClearAuthorAsync(Guid userId, CancellationToken ct);
    void Add(WhatsAppInboxAttention settings);
}

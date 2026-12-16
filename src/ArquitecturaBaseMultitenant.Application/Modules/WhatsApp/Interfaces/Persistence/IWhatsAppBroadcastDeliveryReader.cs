using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;

public interface IWhatsAppBroadcastDeliveryReader
{
    Task<WhatsAppBroadcastDeliveryRow?> FindAsync(Guid outboxMessageId, CancellationToken ct);
    Task<IReadOnlyList<WhatsAppBroadcastDeliveryRow>> ListSettledAsync(Guid broadcastId, int limit, CancellationToken ct);
    Task<IReadOnlyList<Guid>> ListCampaignIdsAsync(IReadOnlyCollection<Guid> outboxMessageIds, CancellationToken ct);
    Task<bool> HasUnfinishedAsync(Guid broadcastId, IReadOnlyCollection<Guid> settledRecipientIds, CancellationToken ct);
}

using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;

public interface IWhatsAppBroadcastDeliveryService
{
    Task<Result<WhatsAppBroadcastPermit>> CheckAsync(Guid outboxMessageId, WhatsAppOutboundMessage message, CancellationToken ct);
}

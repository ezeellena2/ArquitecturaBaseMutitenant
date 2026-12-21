using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;

public interface IWhatsAppAssistantDeliveryService
{
    Task<Result<bool>> BeginAsync(Guid outboxMessageId, WhatsAppOutboundMessage message, Guid? sendingChannelId, CancellationToken ct);
}

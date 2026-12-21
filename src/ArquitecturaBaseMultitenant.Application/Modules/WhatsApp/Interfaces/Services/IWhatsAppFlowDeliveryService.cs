using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;

public interface IWhatsAppFlowDeliveryService
{
    Task<Result<bool>> CheckAsync(Guid outboxMessageId, WhatsAppOutboundMessage message, Guid? skipSessionId, CancellationToken ct);
}

using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;

public interface IWhatsAppAssistantDeliveryService
{
    Task<Result<bool>> BeginAsync(Guid outboxMessageId, CancellationToken ct);
}

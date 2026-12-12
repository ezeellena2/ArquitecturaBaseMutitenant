using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;

public interface IWhatsAppAssistantActionRepository
{
    void Add(WhatsAppAssistantAction action);
    Task<WhatsAppAssistantAction?> FindAsync(WhatsAppInbox inbox, Guid chatId, Guid actionId, CancellationToken ct);
    Task<WhatsAppAssistantAction?> GetDeliveryForUpdateAsync(Guid outboxMessageId, CancellationToken ct);
    Task<WhatsAppAssistantAction?> GetForUpdateAsync(Guid chatId, Guid actionId, CancellationToken ct);
    Task<bool> IsTerminalFailureAsync(Guid outboxMessageId, CancellationToken ct);
}

using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;

public interface IWhatsAppAssistantActionRepository
{
    void Add(WhatsAppAssistantAction action);
    Task<WhatsAppAssistantAction?> FindAsync(WhatsAppInbox inbox, Guid chatId, Guid actionId, CancellationToken ct);
    Task<WhatsAppAssistantAction?> GetDeliveryForUpdateAsync(Guid outboxMessageId, CancellationToken ct);
    Task<WhatsAppAssistantAction?> GetForUpdateAsync(Guid chatId, Guid actionId, CancellationToken ct);
    Task<Guid?> FindLatestProposalActionIdAsync(Guid chatId, CancellationToken ct);
    Task<WhatsAppAssistantAction?> FindByProposalOriginAsync(Guid turnId, Guid proposalId, CancellationToken ct) =>
        Task.FromResult<WhatsAppAssistantAction?>(null);
    Task<WhatsAppAssistantAction?> FindByMessageAsync(Guid chatId, Guid messageId, CancellationToken ct) =>
        Task.FromResult<WhatsAppAssistantAction?>(null);
    Task<bool> IsTerminalFailureAsync(Guid outboxMessageId, CancellationToken ct);
    Task<bool> HasAppliedTurnAsync(Guid chatId, Guid turnId, CancellationToken ct) => Task.FromResult(false);
    Task<bool> HasDocumentOfferAsync(Guid chatId, Guid documentId, CancellationToken ct) => Task.FromResult(false);
}

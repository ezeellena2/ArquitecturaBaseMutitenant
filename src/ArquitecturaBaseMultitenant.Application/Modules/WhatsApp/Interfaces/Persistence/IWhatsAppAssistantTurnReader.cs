using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;

public interface IWhatsAppAssistantTurnReader
{
    Task<string?> FindLatestInboundWamidAsync(Guid chatId, Guid messageId, CancellationToken ct);
    Task<IReadOnlyList<ConversationTurnMessage>> ListHistoryAsync(Guid chatId, Guid triggerMessageId, DateTime sinceUtc, CancellationToken ct);
    Task<IReadOnlyList<ConversationPriorAction>> ListPriorActionsAsync(Guid chatId, CancellationToken ct);
    Task<IReadOnlySet<Guid>> ListDeclinedFormsAsync(Guid chatId, Guid[] definitionIds, DateTime? cutoffUtc, CancellationToken ct);
    Task<WhatsAppAssistantDraftResponse?> FindDraftAsync(WhatsAppInbox inbox, Guid chatId, CancellationToken ct);
    Task<IReadOnlyList<WhatsAppFormSuggestionResponse>> ListFormSuggestionsAsync(WhatsAppInbox inbox, Guid chatId, string kind,
        DateTime sinceUtc, CancellationToken ct, bool includeAssistant = false, bool includeDocuments = false) =>
        Task.FromResult<IReadOnlyList<WhatsAppFormSuggestionResponse>>([]);
}

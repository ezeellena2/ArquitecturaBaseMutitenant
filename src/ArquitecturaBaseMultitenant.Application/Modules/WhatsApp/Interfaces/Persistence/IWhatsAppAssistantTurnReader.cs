using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;

public interface IWhatsAppAssistantTurnReader
{
    Task<string?> FindLatestInboundWamidAsync(Guid chatId, Guid messageId, CancellationToken ct);
    Task<IReadOnlyList<ConversationTurnMessage>> ListHistoryAsync(Guid chatId, Guid triggerMessageId, DateTime sinceUtc, CancellationToken ct);
    /// <summary>Lo mismo hasta ese mensaje, sin lo que llegó después. Sin ese mensaje en el chat no devuelve nada.</summary>
    Task<IReadOnlyList<ConversationTurnMessage>> ListHistoryUntilAsync(Guid chatId, Guid triggerMessageId, DateTime sinceUtc, CancellationToken ct) =>
        ListHistoryAsync(chatId, triggerMessageId, sinceUtc, ct);
    /// <summary>Todo lo recibido desde esa hora, de cualquier tipo, del más viejo al más nuevo y con tope.</summary>
    Task<IReadOnlyList<WhatsAppInboundRow>> ListInboundAsync(Guid chatId, DateTime sinceUtc, int take, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<WhatsAppInboundRow>>([]);
    /// <summary>Si alguien contestó desde la bandeja o desde el celular a partir de esa hora.</summary>
    Task<bool> HasPersonReplySinceAsync(Guid chatId, DateTime sinceUtc, CancellationToken ct) => Task.FromResult(false);
    /// <summary>Si el asistente ya derivó el chat a una persona después de esa hora.</summary>
    Task<bool> HasHandoffSinceAsync(Guid chatId, DateTime sinceUtc, CancellationToken ct) => Task.FromResult(false);
    Task<IReadOnlyList<ConversationPriorAction>> ListPriorActionsAsync(Guid chatId, CancellationToken ct);
    Task<IReadOnlySet<Guid>> ListDeclinedFormsAsync(Guid chatId, Guid[] definitionIds, DateTime? cutoffUtc, CancellationToken ct);
    Task<WhatsAppAssistantDraftResponse?> FindDraftAsync(WhatsAppInbox inbox, Guid chatId, CancellationToken ct);
    Task<IReadOnlyList<WhatsAppFormSuggestionResponse>> ListFormSuggestionsAsync(WhatsAppInbox inbox, Guid chatId, string kind,
        DateTime sinceUtc, CancellationToken ct, bool includeAssistant = false, bool includeDocuments = false) =>
        Task.FromResult<IReadOnlyList<WhatsAppFormSuggestionResponse>>([]);
}

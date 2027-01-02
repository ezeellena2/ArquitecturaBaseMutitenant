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
    Task<bool> IsSentAsync(Guid outboxMessageId, CancellationToken ct) => Task.FromResult(false);
    Task<bool> HasAppliedTurnAsync(Guid chatId, Guid turnId, CancellationToken ct) => Task.FromResult(false);
    Task<bool> HasDocumentOfferAsync(Guid chatId, Guid documentId, CancellationToken ct) => Task.FromResult(false);
    /// <summary>La última fila de esa clase en el chat, sin seguimiento.</summary>
    Task<WhatsAppAssistantAction?> FindLatestAsync(Guid chatId, string kind, CancellationToken ct) => Task.FromResult<WhatsAppAssistantAction?>(null);
    Task<WhatsAppAssistantAction?> FindPersonQuestionAsync(Guid chatId, Guid messageId, CancellationToken ct) =>
        Task.FromResult<WhatsAppAssistantAction?>(null);
    /// <summary>La pregunta de ese mensaje, bajo su bloqueo.</summary>
    Task<WhatsAppAssistantAction?> GetPersonQuestionForUpdateAsync(Guid chatId, Guid messageId, CancellationToken ct) =>
        Task.FromResult<WhatsAppAssistantAction?>(null);
    /// <summary>La fila de esa clase que dejó ese mensaje, sin seguimiento.</summary>
    Task<WhatsAppAssistantAction?> FindPersonRowAsync(Guid chatId, string kind, Guid messageId, CancellationToken ct) =>
        Task.FromResult<WhatsAppAssistantAction?>(null);
    /// <summary>La misma, bajo su bloqueo.</summary>
    Task<WhatsAppAssistantAction?> GetPersonRowForUpdateAsync(Guid chatId, string kind, Guid messageId, CancellationToken ct) =>
        Task.FromResult<WhatsAppAssistantAction?>(null);
    /// <summary>
    /// El mensaje de la pregunta más vieja que todavía no llegó al Asistente de esa persona, sin contar <paramref name="exceptMessageId"/>. Una
    /// anterior a <paramref name="sinceUtc"/> o sin sus referencias ya no se puede contestar y no tapa a las demás.
    /// </summary>
    Task<Guid?> FindWaitingPersonQuestionAsync(Guid chatId, DateTime sinceUtc, Guid? exceptMessageId, CancellationToken ct) =>
        Task.FromResult<Guid?>(null);
    /// <summary>Las filas de esa clase desde esa hora, de la más nueva a la más vieja y con tope, sin seguimiento.</summary>
    Task<IReadOnlyList<WhatsAppAssistantAction>> ListPersonRowsAsync(Guid chatId, string kind, DateTime sinceUtc, int take, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<WhatsAppAssistantAction>>([]);
}

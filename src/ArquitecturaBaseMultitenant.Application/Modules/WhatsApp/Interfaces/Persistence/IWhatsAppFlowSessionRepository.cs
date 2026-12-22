using ArquitecturaBaseMultitenant.Application.Models.Retention;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;

/// <summary>Persistencia de sesiones de formularios enviados desde conversaciones de WhatsApp de la organización (E14, §3 y §6.6).</summary>
public interface IWhatsAppFlowSessionRepository
{
    void Add(WhatsAppFlowSession session);

    Task<WhatsAppFlowSession?> GetByTokenHashForUpdateAsync(string tokenHash, CancellationToken ct);

    Task<WhatsAppFlowSession?> GetForUpdateAsync(Guid sessionId, CancellationToken ct);

    /// <summary>Identidades de envíos abiertos candidatos en el canal y conversación de la persona, antes de tomar sus locks.</summary>
    Task<IReadOnlyList<WhatsAppFlowResendCandidate>> ListResendCandidatesAsync(Guid channelId, string waId,
        DateTime lostAtUtc, DateTime nowUtc, (DateTime SentAtUtc, Guid Id)? after, int limit, CancellationToken ct);

    Task<WhatsAppFlowSession?> GetByResponseMessageForUpdateAsync(Guid responseMessageId, CancellationToken ct);

    Task<WhatsAppFlowSession?> FindWaitingLocationAsync(Guid conversationId, Guid? sessionId, DateTime occurredAtUtc, DateTime nowUtc,
        CancellationToken ct);
    Task<WhatsAppFlowSession?> FindLatestOfferedForUpdateAsync(Guid conversationId, DateTime nowUtc,
        CancellationToken ct);

    Task<IReadOnlyList<Guid>> ListOrganizationIdsWithExpiredOffersAsync(DateTime nowUtc, CancellationToken ct);

    Task<(IReadOnlyList<WhatsAppFlowSession> Sessions, RetentionCursor? Next)> LockExpiredOffersAsync(DateTime nowUtc, RetentionCursor? after, int limit, CancellationToken ct);

    Task<IReadOnlyList<WhatsAppFlowSession>> ListInvolvingUserAsync(Guid userId, CancellationToken ct);
}

public sealed record WhatsAppFlowResendCandidate(Guid SessionId, Guid SenderUserId, Guid ConversationId, DateTime SentAtUtc);

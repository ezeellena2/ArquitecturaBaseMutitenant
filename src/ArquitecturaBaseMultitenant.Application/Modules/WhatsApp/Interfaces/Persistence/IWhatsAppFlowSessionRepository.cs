using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;

/// <summary>Persistencia de sesiones de formularios enviados desde conversaciones de WhatsApp de la organización (E14, §3 y §6.6).</summary>
public interface IWhatsAppFlowSessionRepository
{
    void Add(WhatsAppFlowSession session);

    Task<WhatsAppFlowSession?> GetByTokenHashForUpdateAsync(string tokenHash, CancellationToken ct);

    Task<WhatsAppFlowSession?> GetForUpdateAsync(Guid sessionId, CancellationToken ct);

    Task<WhatsAppFlowSession?> GetByResponseMessageForUpdateAsync(Guid responseMessageId, CancellationToken ct);

    Task<IReadOnlyList<Guid>> ListOrganizationIdsWithExpiredOffersAsync(DateTime nowUtc, DateTime abandonedBeforeUtc, CancellationToken ct);

    Task<IReadOnlyList<WhatsAppFlowSession>> ListExpiredOffersAsync(DateTime nowUtc, DateTime abandonedBeforeUtc, int limit, CancellationToken ct);

    Task<IReadOnlyList<WhatsAppFlowSession>> ListInvolvingUserAsync(Guid userId, CancellationToken ct);
}

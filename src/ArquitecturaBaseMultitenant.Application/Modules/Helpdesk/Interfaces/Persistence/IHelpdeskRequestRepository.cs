using ArquitecturaBaseMultitenant.Domain.Helpdesk;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;

/// <summary>Consulta el cupo de la persona y registra el pedido junto a su participación en la organización activa.</summary>
public interface IHelpdeskRequestRepository
{
    /// <summary>Fecha del enésimo pedido más reciente, sin distinguir canal ni período. Nulo si todavía hay lugar.</summary>
    Task<DateTime?> FindLimitingRequestAsync(Guid authorId, DateTime afterUtc, int limit, CancellationToken ct);

    Task LockCredentialAsync(Guid credentialId, CancellationToken ct);

    Task<DateTime?> FindCredentialLimitAsync(Guid credentialId, DateTime afterUtc, int limit, CancellationToken ct);

    Task<bool> HasReceiptAsync(Guid id, Guid credentialId, CancellationToken ct);

    void Add(HelpdeskRequest request, HelpdeskParticipant? author);

    void AddCapture(HelpdeskRequestFile link);
}

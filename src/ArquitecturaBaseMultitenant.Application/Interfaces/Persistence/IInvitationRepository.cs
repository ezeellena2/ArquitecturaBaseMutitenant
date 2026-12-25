using ArquitecturaBaseMultitenant.Domain.Invitations;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

/// <summary>Lectura seguida y escrituras de invitaciones dentro del alcance y la UoW del llamador.</summary>
public interface IInvitationRepository
{
    Task LockAsync(Guid invitationId, CancellationToken cancellationToken);
    Task LockDestinationAsync(InvitationIdentity destination, CancellationToken cancellationToken);
    Task<Invitation?> GetByIdAsync(Guid id, CancellationToken cancellationToken);
    Task<Invitation?> GetPendingByDestinationAsync(InvitationIdentity destination, CancellationToken cancellationToken);
    Task<IReadOnlyList<Invitation>> ListPendingByDestinationsAsync(IReadOnlyCollection<InvitationIdentity> destinations,
        CancellationToken cancellationToken);
    Task<IReadOnlyList<Invitation>> ListPendingForMemberAsync(Guid memberId,
        CancellationToken cancellationToken);

    /// <summary>
    /// Hasta <paramref name="limit"/> invitaciones que vencieron pendientes y todavía no quedaron en la auditoría
    /// (<see cref="Invitation.HasUnrecordedExpiry"/>), las más viejas primero.
    /// </summary>
    Task<IReadOnlyList<Invitation>> ListUnrecordedExpiriesAsync(DateTime nowUtc, int limit,
        CancellationToken cancellationToken);

    /// <summary>
    /// Reserva hasta el commit, sin esperar, el registro del vencimiento de esas invitaciones y devuelve las que le tocan a esta
    /// transacción. Quedan afuera la que ya está registrada, la que se aceptó o se revocó a tiempo, y la que otra transacción está
    /// registrando, aceptando, revocando o reenviando en este momento.
    /// </summary>
    Task<IReadOnlyList<Guid>> ClaimUnrecordedExpiriesAsync(IReadOnlyCollection<Guid> invitationIds,
        CancellationToken cancellationToken);
    void Add(Invitation invitation);
}

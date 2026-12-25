using ArquitecturaBaseMultitenant.Application.Models.Invitations;
using ArquitecturaBaseMultitenant.Application.Models.Retention;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

/// <summary>
/// ADR 0062: el borrado de las invitaciones de la organización activa, dentro de la transacción del llamador. Borra por
/// condición, sin cargarlas: no deja una entrada de auditoría por fila.
/// </summary>
public interface IInvitationRetentionRepository
{
    /// <summary>Las organizaciones, en cualquier estado, con un vencimiento que todavía no quedó en la auditoría.</summary>
    Task<IReadOnlyList<Guid>> ListOrganizationIdsWithUnrecordedExpiriesAsync(
        DateTime nowUtc, CancellationToken cancellationToken);

    /// <summary>
    /// Las organizaciones, en cualquier estado, con algo que borrar: una cerrada (<see cref="DeleteClosedAsync"/>) o una vencida sin
    /// aceptar (<see cref="FindExpiredAsync"/>) antes de <paramref name="closedBeforeUtc"/>.
    /// </summary>
    Task<IReadOnlyList<Guid>> ListOrganizationIdsWithExpiredClosedAsync(
        DateTime closedBeforeUtc, CancellationToken cancellationToken);

    /// <summary>
    /// Mira hasta <paramref name="limit"/> invitaciones aceptadas o revocadas que se mandaron antes de
    /// <paramref name="closedBeforeUtc"/>, después de <paramref name="after"/> en el orden en que se mandaron, y borra las que se
    /// cerraron antes de esa fecha y tienen otra más nueva de la misma persona al mismo destino. Nunca una pendiente, ni una cuyo
    /// vencimiento todavía no quedó en la auditoría.
    /// </summary>
    Task<RetentionBatch> DeleteClosedAsync(DateTime closedBeforeUtc, RetentionCursor? after, int limit,
        CancellationToken cancellationToken);

    /// <summary>
    /// La que sigue a <paramref name="after"/>, por fecha de vencimiento, entre las que vencieron sin aceptarse antes de
    /// <paramref name="expiredBeforeUtc"/> y ya tienen su vencimiento en la auditoría. La del Dueño que invitó Plataforma se conserva
    /// mientras la organización no esté cerrada. Se lee sin bloquearla: quien la borra toma antes sus locks.
    /// </summary>
    Task<ExpiredInvitationRow?> FindExpiredAsync(DateTime expiredBeforeUtc, RetentionCursor? after,
        CancellationToken cancellationToken);

    /// <summary>Borra esa invitación si sigue vencida y sin aceptar. Falso si otra transacción la cerró o la borró antes.</summary>
    Task<bool> DeleteExpiredAsync(Guid invitationId, DateTime expiredBeforeUtc, CancellationToken cancellationToken);
}

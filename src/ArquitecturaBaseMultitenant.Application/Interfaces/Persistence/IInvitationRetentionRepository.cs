using ArquitecturaBaseMultitenant.Application.Models.Invitations;
using ArquitecturaBaseMultitenant.Application.Models.Retention;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

/// <summary>
/// ADR 0062: qué invitaciones de la organización activa se pueden borrar, y su borrado, dentro de la transacción del llamador. Borra
/// por condición, sin cargarlas: no deja una entrada de auditoría por fila.
/// </summary>
public interface IInvitationRetentionRepository
{
    /// <summary>
    /// Las organizaciones, en cualquier estado, con una invitación que vence hasta <paramref name="untilUtc"/> y todavía no quedó en la
    /// auditoría.
    /// </summary>
    Task<IReadOnlyList<Guid>> ListOrganizationIdsWithUnrecordedExpiriesAsync(
        DateTime untilUtc, CancellationToken cancellationToken);

    /// <summary>
    /// Las organizaciones, en cualquier estado, con algo que borrar: una cerrada (<see cref="DeleteClosedAsync"/>) o una vencida sin
    /// aceptar (<see cref="ListExpiredAsync"/>) antes de <paramref name="closedBeforeUtc"/>. No mira a quién conserva cada módulo: donde
    /// solo quedan esas, la corrida entra, las recorre una vez y no borra nada.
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
    /// Hasta <paramref name="limit"/> después de <paramref name="after"/>, por fecha de vencimiento, de las que vencieron sin aceptarse
    /// antes de <paramref name="expiredBeforeUtc"/> y ya tienen su vencimiento en la auditoría. La del Dueño que invitó Plataforma se
    /// conserva mientras la organización no esté cerrada. Se leen sin bloquearlas y fuera de la transacción: quien borra una toma antes
    /// sus locks y <see cref="DeleteExpiredAsync"/> la vuelve a mirar.
    /// </summary>
    Task<IReadOnlyList<ExpiredInvitationRow>> ListExpiredAsync(DateTime expiredBeforeUtc, RetentionCursor? after, int limit,
        CancellationToken cancellationToken);

    /// <summary>Borra esa invitación si sigue vencida y sin aceptar. Falso si otra transacción la cerró o la borró antes.</summary>
    Task<bool> DeleteExpiredAsync(Guid invitationId, DateTime expiredBeforeUtc, CancellationToken cancellationToken);
}

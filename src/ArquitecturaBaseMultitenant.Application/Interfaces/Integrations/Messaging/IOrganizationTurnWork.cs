using ArquitecturaBaseMultitenant.Application.Models.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;

/// <summary>
/// El trabajo pendiente de un mensaje <see cref="QueuedMessageFairnessKind.PerOrganizationTurn"/> (ADR 0080): lo implementa el
/// servicio del módulo sobre su tabla, en el alcance de la organización del turno, y lo corre el turno común de Infrastructure,
/// que toma el lugar de la organización, decide el tramo y calcula las esperas. Cada método abre su propia unidad de trabajo:
/// el turno común no abre transacciones (ADR 0039).
/// </summary>
public interface IOrganizationTurnWork<in TTurn>
    where TTurn : class, IOrganizationTurnMessage
{
    /// <summary>
    /// Reclama el ítem vencido más viejo del alcance activo con <c>FOR UPDATE SKIP LOCKED</c> y corre su próxima vez a
    /// <paramref name="claimedUntilUtc"/>, para que otra copia no lo tome mientras se procesa; null si no queda ninguno vencido.
    /// Si la copia se cae, el ítem vuelve a vencer solo.
    /// </summary>
    Task<OrganizationTurnItem?> ClaimNextDueAsync(DateTime nowUtc, DateTime claimedUntilUtc, CancellationToken ct);

    /// <summary>
    /// Procesa el ítem reclamado y deja su estado final, o devuelve <see cref="OrganizationTurnItemOutcome.RetryLater"/> sin
    /// tocar sus intentos. Lanzar cuenta como reintento: un ítem que falla no hace fallar el turno.
    /// </summary>
    Task<OrganizationTurnItemOutcome> ProcessAsync(TTurn turn, OrganizationTurnItem item, CancellationToken ct);

    /// <summary>
    /// Anota el reintento en la fila: suma un intento y la próxima vez queda en <paramref name="nextAttemptAtUtc"/>; con null,
    /// se agotaron las esperas y el ítem pasa a su estado final de falla.
    /// </summary>
    Task RecordRetryAsync(TTurn turn, OrganizationTurnItem item, DateTime? nextAttemptAtUtc, CancellationToken ct);

    /// <summary>
    /// Si en el alcance activo queda algún ítem pendiente, vuelve a encolar el turno con <see cref="IOrganizationTurnQueue"/>
    /// al final de la cola, agendado para la próxima vez más cercana, y devuelve esa espera (cero si ya venció); null si no
    /// queda ninguno o si otro turno de la organización ya tomó la marca. En la misma unidad de trabajo, antes de consultar,
    /// libera la marca solo si coincide con <paramref name="turnId"/>. Calcula la espera con <paramref name="delayUntil"/>
    /// dentro de la transacción para que el consumidor pueda abortar el relevo si no logró reclamar trabajo vencido.
    /// </summary>
    Task<TimeSpan?> RequeueIfPendingAsync(TTurn turn, Guid turnId, Func<DateTime, TimeSpan> delayUntil, CancellationToken ct);
}

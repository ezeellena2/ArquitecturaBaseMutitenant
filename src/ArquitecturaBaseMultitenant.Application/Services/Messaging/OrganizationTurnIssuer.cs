using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Services.Messaging;

/// <summary>
/// Encola el turno de una organización (ADR 0080) para el trabajo de un módulo fuera de la unidad de trabajo de un productor:
/// la vuelta al final de la cola al terminar un tramo y el rescate. No abre transacciones (ADR 0039): el servicio que lo llama,
/// que es el caso de uso, abre la suya y encola adentro con <see cref="TurnSend{TTurn}"/>; al cerrarse el envío, si la
/// transacción no se confirmó, suelta la marca que tomó, para que el rescate no espere a que venza.
/// </summary>
internal sealed class OrganizationTurnIssuer(IOrganizationTurnQueue turns, TimeProvider clock)
{
    /// <summary>Un envío del turno, para una sola transacción del llamador; se cierra con <c>await using</c>.</summary>
    internal TurnSend<TTurn> Begin<TTurn>()
        where TTurn : class, IOrganizationTurnMessage => new(turns, clock);

    /// <summary>
    /// Lo que encola una transacción del llamador: <see cref="ResumeAsync"/> o <see cref="RequeueAsync"/> van adentro,
    /// <see cref="Settle"/> recibe su resultado y, si no se confirmó, el cierre suelta la marca del turno encolado.
    /// </summary>
    internal sealed class TurnSend<TTurn>(IOrganizationTurnQueue turns, TimeProvider clock) : IAsyncDisposable
        where TTurn : class, IOrganizationTurnMessage
    {
        private TTurn? _sent;
        private TimeSpan? _delay;
        private bool _committed;

        /// <summary>La espera con la que quedó encolada la vuelta; null si no se encoló o si la transacción no se confirmó.</summary>
        internal TimeSpan? Delay => _committed && _sent is not null ? _delay : null;

        /// <summary>
        /// El rescate, en la transacción del llamador: encola ya el turno que arma <paramref name="create"/> si la organización
        /// no tiene otro vigente; con null (el alcance no es del módulo), no hace nada. <paramref name="create"/> recibe el id y
        /// el carril del turno (0 en un mensaje de un solo carril).
        /// </summary>
        internal async Task<Result> ResumeAsync(Func<Guid, int, TTurn>? create, CancellationToken ct)
        {
            if (create is not null) _sent = await turns.TrySendAsync(create, TimeSpan.Zero, ct);
            return Result.Success();
        }

        /// <summary>
        /// La vuelta del turno, en la transacción del llamador: si <paramref name="findNextDueAtUtc"/> encuentra un ítem
        /// pendiente, encola el turno al final de la cola, agendado para su vencimiento (cero si ya venció), salvo que otro turno
        /// de la organización ya haya tomado la marca.
        /// </summary>
        internal async Task<Result> RequeueAsync(TTurn turn, Guid turnId, Func<CancellationToken, Task<DateTime?>> findNextDueAtUtc,
            Func<Guid, int, TTurn> create, CancellationToken ct)
        {
            if (!await turns.TryReleaseForHandoffAsync(turn, turnId, ct)) return Result.Success();
            if (await findNextDueAtUtc(ct) is not { } dueAtUtc) return Result.Success();

            var wait = dueAtUtc - clock.GetUtcNow().UtcDateTime;
            _delay = wait > TimeSpan.Zero ? wait : TimeSpan.Zero;
            _sent = await turns.TrySendOnLaneAsync(create, turn.Lane, _delay.Value, ct);
            return Result.Success();
        }

        /// <summary>Anota si la transacción se confirmó y devuelve su resultado.</summary>
        internal Result Settle(Result result)
        {
            _committed = result.IsSuccess;
            return result;
        }

        public async ValueTask DisposeAsync()
        {
            if (!_committed && _sent is not null) await turns.ReleaseAsync(_sent, CancellationToken.None);
        }
    }
}

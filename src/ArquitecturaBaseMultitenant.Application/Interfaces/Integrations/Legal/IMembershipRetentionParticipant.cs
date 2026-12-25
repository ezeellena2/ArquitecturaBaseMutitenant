namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Legal;

/// <summary>
/// Pregunta neutral antes de que alguien salga solo de la organización porque su invitación venció hace más del plazo (ADR 0062): la
/// contestan los módulos que guardan datos de la persona, para que no se pierdan sin que nadie lo decida. Sin módulos que la
/// contesten no se conserva a nadie, y la contestan también apagados, porque los datos siguen guardados. Corre en el alcance de la
/// organización del llamador. Revocar la invitación o quitar a la persona a mano no preguntan.
/// </summary>
public interface IMembershipRetentionParticipant
{
    /// <summary>De esas personas, las que hay que conservar. Es para elegir: una consulta para todo el lote y sin bloqueos.</summary>
    Task<IReadOnlyCollection<Guid>> ListRetainedAsync(IReadOnlyCollection<Guid> memberIds, CancellationToken ct);

    /// <summary>
    /// Si hay que conservar a esa persona, en la UoW del llamador y justo antes de sacarla. Toma primero el bloqueo con el que el módulo
    /// le guarda datos: quien los estaba cargando termina antes y cuenta, y quien llega después ya no la encuentra.
    /// </summary>
    Task<bool> LockAndCheckRetainedAsync(Guid memberId, CancellationToken ct);
}

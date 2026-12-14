namespace ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;

/// <summary>
/// Participante del despertador de un solo paso al iniciar el host (<see cref="BackgroundWakeupBootstrap"/>) y de la única red de
/// seguridad cada 15 minutos (<see cref="BackgroundSafetyNetJob"/>, enmienda 2026-12-08 a ADR 0076, KAN-472). En reposo ejecuta a
/// lo sumo una lectura liviana sin abrir transacción ni emitir registros informativos.
/// </summary>
public interface IBackgroundSafetyNetParticipant
{
    /// <param name="startedAtUtc">
    /// En el despertador del arranque, el instante en que arrancó la copia: solo lo anterior quedó de una copia que se cortó,
    /// porque lo que se creó después lo atiende esta misma copia, que ya recibe pedidos mientras el despertador corre (KAN-712).
    /// En la red periódica, <c>null</c>: cada participante espera su antigüedad mínima.
    /// </param>
    /// <param name="cancellationToken">Corta la pasada al apagar la copia o al perder el lock.</param>
    Task RunAsync(DateTime? startedAtUtc, CancellationToken cancellationToken);
}

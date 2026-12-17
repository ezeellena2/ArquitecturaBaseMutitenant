namespace ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;

/// <summary>
/// Participante de la recuperación única de <see cref="BackgroundWakeupBootstrap"/>.
/// </summary>
public interface IBackgroundSafetyNetParticipant
{
    /// <param name="startedAtUtc">
    /// En el despertador del arranque, el instante en que arrancó la copia: solo lo anterior quedó de una copia que se cortó,
    /// porque lo que se creó después lo atiende esta misma copia, que ya recibe pedidos mientras el despertador corre (KAN-712).
    /// En una ejecución manual, <c>null</c> aplica la antigüedad mínima del participante.
    /// </param>
    /// <param name="cancellationToken">Corta la pasada al apagar la copia o al perder el lock.</param>
    Task RunAsync(DateTime? startedAtUtc, CancellationToken cancellationToken);
}

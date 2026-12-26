namespace ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;

/// <summary>
/// Participante de la recuperación única de <see cref="BackgroundWakeupBootstrap"/>.
/// </summary>
public interface IBackgroundSafetyNetParticipant
{
    /// <param name="startedAtUtc">
    /// En el despertador del arranque, el instante en que arrancó la copia: solo lo anterior quedó de una copia que se cortó,
    /// porque lo que se creó después lo atiende esta misma copia, que ya recibe pedidos mientras el despertador corre (KAN-712).
    /// Cuando vuelve RabbitMQ, el instante en que volvió: lo publicado antes pudo perderse con la cola.
    /// En la vuelta de una hora después, <c>null</c>: vale la antigüedad mínima del participante, y no hace nada el que al arrancar ya
    /// dejó en la cola su propia señal para esa hora.
    /// </param>
    /// <param name="cancellationToken">Corta la pasada al apagar la copia o al perder el lock.</param>
    Task RunAsync(DateTime? startedAtUtc, CancellationToken cancellationToken);
}

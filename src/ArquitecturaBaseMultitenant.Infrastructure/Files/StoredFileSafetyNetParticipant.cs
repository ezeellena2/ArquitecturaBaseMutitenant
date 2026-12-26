using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;

namespace ArquitecturaBaseMultitenant.Infrastructure.Files;

/// <summary>
/// Al arrancar una copia, una hora después y cada vez que vuelve RabbitMQ, vuelve a pedir los borrados que nadie está haciendo: los que dejó
/// la versión anterior, que se rinde a los minutos, y los que se perdieron con la cola. Así no esperan la pasada diaria, ni dependen de que
/// esté encendida. El que otra pasada ya había vuelto a pedir espera su plazo, de hasta un día.
/// </summary>
internal sealed class StoredFileSafetyNetParticipant(StoredFileSafetyNetJob job) : IBackgroundSafetyNetParticipant
{
    /// <summary>Los demás rescates del arranque esperan a este: lo que no entre queda para la vuelta siguiente.</summary>
    private static readonly TimeSpan Budget = TimeSpan.FromMinutes(1);

    public Task RunAsync(DateTime? startedAtUtc, CancellationToken cancellationToken) => job.RequeueReleasedAsync(cancellationToken, Budget);
}

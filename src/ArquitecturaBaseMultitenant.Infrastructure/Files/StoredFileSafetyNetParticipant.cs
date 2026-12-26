using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;

namespace ArquitecturaBaseMultitenant.Infrastructure.Files;

/// <summary>
/// Al arrancar una copia, vuelve a pedir los borrados que nadie está haciendo: los que dejó la versión anterior, que se rinde a los
/// minutos, y los que se perdieron con la cola de RabbitMQ. Así no esperan la pasada diaria, ni dependen de que esté encendida.
/// </summary>
internal sealed class StoredFileSafetyNetParticipant(StoredFileSafetyNetJob job) : IBackgroundSafetyNetParticipant
{
    public Task RunAsync(DateTime? startedAtUtc, CancellationToken cancellationToken) => job.RequeueReleasedAsync(cancellationToken);
}

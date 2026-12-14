using ArquitecturaBaseMultitenant.Application.Configuration.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;

/// <summary>
/// Participante de la red de seguridad para el outbox persistente (KAN-401, KAN-472): con <c>Messaging:Outbox:DrainInBackground</c>
/// prendido hace una única consulta de lectura y, si hay alguna fila vencida sin reclamar, encola <c>DrainOutbox</c>. En reposo no
/// abre transacción ni escribe registros informativos.
/// </summary>
internal sealed partial class OutboxSafetyNetParticipant(
    IServiceScopeFactory scopes,
    IOptions<OutboxOptions> options,
    ILogger<OutboxSafetyNetParticipant> logger) : IBackgroundSafetyNetParticipant
{
    public async Task RunAsync(DateTime? startedAtUtc, CancellationToken cancellationToken)
    {
        _ = startedAtUtc;
        if (!options.Value.DrainInBackground)
        {
            return;
        }

        await using var scope = scopes.CreateAsyncScope();
        var channels = scope.ServiceProvider.GetServices<IChannelSender>()
            .Select(static sender => sender.Key)
            .ToArray();
        if (channels.Length == 0)
        {
            return;
        }

        var store = scope.ServiceProvider.GetRequiredService<IOutboxDispatchStore>();
        if (!await store.HasDueAsync(channels, cancellationToken))
        {
            return;
        }

        var enqueued = await scope.ServiceProvider.GetRequiredService<IOutboxDrainService>()
            .EnqueueSignalAsync(delay: null, cancellationToken);
        if (enqueued.IsFailure)
        {
            LogFailed(logger, enqueued.Error.Code);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Outbox safety net wakeup failed: {Failure}")]
    private static partial void LogFailed(ILogger logger, string failure);
}

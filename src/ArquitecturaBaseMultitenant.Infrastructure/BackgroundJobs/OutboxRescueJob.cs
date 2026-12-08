using ArquitecturaBaseMultitenant.Application.Configuration.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Infrastructure.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;

/// <summary>
/// Rescate por minuto del outbox persistente (ADR 0076 §5, KAN-401): con <c>Messaging:Outbox:DrainInBackground</c>
/// prendido hace una sola consulta de lectura y, si hay alguna fila vencida sin reclamar, encola <c>DrainOutbox</c>
/// desde Plataforma. En reposo no abre transacción ni emite registros informativos.
/// </summary>
internal sealed partial class OutboxRescueJob(
    IServiceScopeFactory scopes,
    IOptions<OutboxOptions> options,
    ILogger<OutboxRescueJob> logger) : IScheduledJob
{
    public static string Id => "messaging.outbox-rescue";

    public static string Cron => "* * * * *";

    public async Task RunAsync(CancellationToken ct)
    {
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
        if (!await store.HasDueAsync(channels, ct))
        {
            return;
        }

        var enqueued = await scope.ServiceProvider.GetRequiredService<IOutboxDrainService>()
            .EnqueueSignalAsync(delay: null, ct);
        if (enqueued.IsFailure)
        {
            LogFailed(logger, enqueued.Error.Code);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Outbox rescue failed: {Failure}")]
    private static partial void LogFailed(ILogger logger, string failure);
}

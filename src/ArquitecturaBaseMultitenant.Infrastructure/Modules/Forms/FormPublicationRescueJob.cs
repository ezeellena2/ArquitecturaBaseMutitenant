using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Infrastructure.Queues;
using ArquitecturaBaseMultitenant.Infrastructure.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms;

/// <summary>
/// Rescate por minuto de publicaciones de Formularios (ADR 0076 §4 y §5, KAN-427): hace una única consulta de lectura
/// sobre las publicaciones listas desde hace más de un minuto, sin lease vivo y cuya organización tiene <c>forms</c>
/// habilitado, y las vuelve a encolar en <c>forms</c> desde Plataforma, salvo que la cola ya tenga sobres esperando (no
/// duplica ni la llena cuando ninguna copia la consume). Así una organización que vuelve a prender
/// Formularios retoma sus publicaciones abiertas en menos de un minuto, y en reposo no abre transacción ni emite
/// registros informativos.
/// </summary>
internal sealed partial class FormPublicationRescueJob(
    IServiceScopeFactory scopes,
    TimeProvider clock,
    ILogger<FormPublicationRescueJob> logger) : IScheduledJob
{
    public static string Id => "forms.publication-rescue";

    public static string Cron => "* * * * *";

    private static readonly TimeSpan MinimumReadyAge = TimeSpan.FromMinutes(1);
    private const int BatchSize = 10;

    public async Task RunAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var repository = scope.ServiceProvider.GetRequiredService<IFormPublicationRepository>();
        var rescuableIds = await repository.ListRescuableIdsAsync(nowUtc, nowUtc - MinimumReadyAge, BatchSize, ct);
        if (rescuableIds.Count == 0
            || await scope.ServiceProvider.GetRequiredService<QueuedMessageBacklog>().HasWaitingAsync(FormsModule.PublicationQueue, ct))
        {
            return;
        }

        var enqueued = await scope.ServiceProvider.GetRequiredService<IFormPublicationExecutionService>()
            .EnqueueRescueAsync(rescuableIds, ct);
        if (enqueued.IsFailure)
        {
            LogFailed(logger, enqueued.Error.Code);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Form publication rescue failed: {Failure}")]
    private static partial void LogFailed(ILogger logger, string failure);
}

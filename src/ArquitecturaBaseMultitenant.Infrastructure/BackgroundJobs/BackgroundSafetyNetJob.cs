using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Infrastructure.Scheduling;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;

/// <summary>
/// Única red de seguridad recurrente cada 15 minutos tras cerrar los despertadores de evento y de vencimiento en Wolverine
/// (enmienda 2026-12-08 a ADR 0076, KAN-472). Recorre los <see cref="IBackgroundSafetyNetParticipant"/> registrados por el
/// núcleo y los módulos instalados, aislando cualquier falla técnica de un participante para no frenar a los demás.
/// </summary>
internal sealed class BackgroundSafetyNetJob(
    IEnumerable<IBackgroundSafetyNetParticipant> participants,
    ILogger<BackgroundSafetyNetJob> logger) : IScheduledJob
{
    public static string Id => "platform.background-safety-net";

    public static string Cron => "*/15 * * * *";

    public Task RunAsync(CancellationToken cancellationToken) =>
        ExecuteAsync(startedAtUtc: null, cancellationToken);

    internal async Task ExecuteAsync(DateTime? startedAtUtc, CancellationToken cancellationToken)
    {
        foreach (var participant in participants)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                await participant.RunAsync(startedAtUtc, cancellationToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                ExceptionLog.Write(logger, participant.GetType().Name, exception);
            }
        }
    }
}

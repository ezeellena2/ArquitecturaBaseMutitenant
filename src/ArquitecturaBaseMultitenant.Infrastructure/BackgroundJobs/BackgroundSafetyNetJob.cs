using ArquitecturaBaseMultitenant.Application.Common.Logging;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;

/// <summary>
/// Al arrancar, recupera lo que quedó sin señal. Una falla técnica de un participante no frena a los demás.
/// </summary>
internal sealed class BackgroundSafetyNetJob(
    IEnumerable<IBackgroundSafetyNetParticipant> participants,
    ILogger<BackgroundSafetyNetJob> logger)
{
    // Mantener la misma clave de exclusión durante la convivencia con la versión anterior.
    public static string Id => "platform.background-safety-net";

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

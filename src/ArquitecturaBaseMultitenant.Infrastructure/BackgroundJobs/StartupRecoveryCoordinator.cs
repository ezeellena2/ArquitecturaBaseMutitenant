using ArquitecturaBaseMultitenant.Application.Common.Logging;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;

/// <summary>
/// Al arrancar, recupera lo que quedó sin señal. Una falla técnica de un participante no frena a los demás.
/// </summary>
internal sealed class StartupRecoveryCoordinator(
    IEnumerable<IBackgroundSafetyNetParticipant> participants,
    ILogger<StartupRecoveryCoordinator> logger)
{
    // Mantener la misma clave de exclusión durante la convivencia con la versión anterior.
    public static string Id => "platform.background-safety-net";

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

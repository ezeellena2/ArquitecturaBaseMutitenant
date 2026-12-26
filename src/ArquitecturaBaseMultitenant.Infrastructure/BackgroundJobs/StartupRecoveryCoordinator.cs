using System.Data.Common;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;

/// <summary>
/// Al arrancar o al volver RabbitMQ, recupera lo que quedó sin señal. Una falla técnica de un participante no frena a los demás.
/// </summary>
internal sealed class StartupRecoveryCoordinator(
    IEnumerable<IBackgroundSafetyNetParticipant> participants,
    ILogger<StartupRecoveryCoordinator> logger)
{
    // Mantener la misma clave de exclusión durante la convivencia con la versión anterior.
    public static string Id => "platform.background-safety-net";

    /// <summary>
    /// Falso si la base cortó a alguno: hay que repetir la pasada entera cuando vuelva. Una falla propia de un participante queda en el
    /// registro y no se repite: daría lo mismo cada vez.
    /// </summary>
    internal async Task<bool> ExecuteAsync(DateTime? startedAtUtc, CancellationToken cancellationToken)
    {
        var finished = true;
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
                finished &= !IsDatabaseDown(exception);
            }
        }

        return finished;
    }

    /// <summary>El proveedor marca como pasajeras las fallas de red y de conexión, que EF envuelve.</summary>
    internal static bool IsDatabaseDown(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
            if (current is DbException { IsTransient: true }) return true;
        return false;
    }
}

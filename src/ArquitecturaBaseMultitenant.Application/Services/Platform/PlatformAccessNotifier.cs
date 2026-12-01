using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Platform;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Services.Platform;

/// <summary>
/// Avisa a los módulos lo que cambió del acceso de una cuenta desde Plataforma (KAN-82): a los
/// <see cref="IPlatformOperatorAccessObserver"/>, dentro de la UoW del cambio, los permisos que le quedan a un operador; a
/// los <see cref="IAccountSuspensionObserver"/>, después del commit, que la cuenta quedó suspendida.
/// </summary>
internal sealed partial class PlatformAccessNotifier(IEnumerable<IPlatformOperatorAccessObserver> operators,
    IEnumerable<IAccountSuspensionObserver> suspensions, ILogger<PlatformAccessNotifier> logger)
{
    internal async Task OperatorAccessChangedAsync(Guid userId, IReadOnlyCollection<string> effectivePermissions, CancellationToken ct)
    {
        foreach (var observer in operators) await observer.AccessChangedAsync(userId, effectivePermissions, ct);
    }

    /// <summary>
    /// Después del commit de la suspensión, best-effort: la suspensión y su SecurityEvent ya quedaron guardados, así que lo que
    /// falle en un módulo (una lectura de la base, una organización caída) queda en el log, no vuelve como error del pedido
    /// ni deja sin aviso a los demás módulos.
    /// </summary>
    internal async Task AccountSuspendedAsync(Guid userId, CancellationToken ct)
    {
        foreach (var observer in suspensions)
        {
            try
            {
                await observer.AccountSuspendedAsync(userId, ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception)
            {
                LogSuspensionObserverFailed(logger, observer.GetType().Name, exception.GetType().Name);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Best-effort account suspension observer {Observer} failed after commit: {ExceptionType}")]
    private static partial void LogSuspensionObserverFailed(ILogger logger, string observer, string exceptionType);
}

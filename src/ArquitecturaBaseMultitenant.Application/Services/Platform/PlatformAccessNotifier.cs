using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Platform;

namespace ArquitecturaBaseMultitenant.Application.Services.Platform;

/// <summary>
/// Avisa a los módulos lo que cambió del acceso de una cuenta desde Plataforma (KAN-82): a los
/// <see cref="IPlatformOperatorAccessObserver"/>, dentro de la UoW del cambio, los permisos que le quedan a un operador; a
/// los <see cref="IAccountSuspensionObserver"/>, después del commit, que la cuenta quedó suspendida.
/// </summary>
internal sealed class PlatformAccessNotifier(IEnumerable<IPlatformOperatorAccessObserver> operators,
    IEnumerable<IAccountSuspensionObserver> suspensions)
{
    internal async Task OperatorAccessChangedAsync(Guid userId, IReadOnlyCollection<string> effectivePermissions, CancellationToken ct)
    {
        foreach (var observer in operators) await observer.AccessChangedAsync(userId, effectivePermissions, ct);
    }

    internal async Task AccountSuspendedAsync(Guid userId, CancellationToken ct)
    {
        foreach (var observer in suspensions) await observer.AccountSuspendedAsync(userId, ct);
    }
}

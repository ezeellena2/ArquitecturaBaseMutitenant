namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Platform;

/// <summary>
/// Observa que Plataforma suspendió una cuenta (KAN-82), después del commit: lo de cada organización donde la cuenta es
/// miembro activo se cambia en el alcance de esa organización y en su propia transacción, que no puede ser la del núcleo
/// (regla 5 de AGENTS.md: nunca se entra a una organización con una transacción abierta).
/// </summary>
public interface IAccountSuspensionObserver
{
    Task AccountSuspendedAsync(Guid userId, CancellationToken ct);
}

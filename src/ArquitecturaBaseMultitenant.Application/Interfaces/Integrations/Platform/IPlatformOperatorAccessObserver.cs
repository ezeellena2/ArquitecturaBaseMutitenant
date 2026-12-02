namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Platform;

/// <summary>
/// Observa, dentro de la UoW del núcleo y con el lock global de operadores tomado, que a un operador de Plataforma le
/// cambiaron los permisos, lo quitaron o lo suspendieron (KAN-82). Recibe los permisos efectivos que le quedan: vacío si
/// dejó de ser operador o lo suspendieron. Así un módulo suelta lo que el operador ya no puede atender, como
/// <c>IMemberAccessObserver</c> en la organización.
/// </summary>
public interface IPlatformOperatorAccessObserver
{
    Task AccessChangedAsync(Guid userId, IReadOnlyCollection<string> effectivePermissions, CancellationToken ct);
}

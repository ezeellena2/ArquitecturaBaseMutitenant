using ArquitecturaBaseMultitenant.Application.Models.Platform;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Platform;

/// <summary>
/// Comprueba la identidad activa y, solo si es la esperada, los permisos propios sobre el proyecto del consumidor. Son consultas: no lee
/// pedidos ni escribe. Los tipos y las transiciones los valida cada consumidor.
/// </summary>
public interface IJiraAccountClient
{
    Task<JiraAccountCheck> CheckAsync(JiraAccountProbe probe, CancellationToken ct);
}

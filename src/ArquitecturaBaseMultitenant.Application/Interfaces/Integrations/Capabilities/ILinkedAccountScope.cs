using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;

/// <summary>
/// Ejecuta una operación del consumidor para una cuenta vinculada en la organización activa.
/// El canal verifica el vínculo y el período. Cada servicio autoriza y abre su propia unidad de trabajo.
/// </summary>
public interface ILinkedAccountScope
{
    Task<Result<TResult>> RunForLinkedAccountAsync<TService, TResult>(Guid linkedAccountId,
        Func<TService, CancellationToken, Task<Result<TResult>>> work, CancellationToken ct) where TService : notnull;
}

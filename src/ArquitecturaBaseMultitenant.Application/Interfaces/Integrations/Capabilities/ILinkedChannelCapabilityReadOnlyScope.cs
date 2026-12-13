using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;

/// <summary>Revalida la cuenta vinculada por el canal y ejecuta una lectura bajo su acceso de organización.</summary>
public interface ILinkedChannelCapabilityReadOnlyScope
{
    Task<Result<TResult>> RunForLinkedAccountAsync<TService, TResult>(Guid linkedAccountId,
        Func<TService, CancellationToken, Task<Result<TResult>>> work, CancellationToken ct) where TService : notnull;
}

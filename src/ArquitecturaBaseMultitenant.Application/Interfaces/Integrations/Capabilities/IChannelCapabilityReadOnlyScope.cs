namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;

/// <summary>Version de solo lectura para un canal que ya vinculó su organización, sin una cuenta ni permisos de persona.</summary>
public interface IChannelCapabilityReadOnlyScope
{
    Task<TResult> RunForChannelAsync<TService, TResult>(Func<TService, CancellationToken, Task<TResult>> work, CancellationToken ct)
        where TService : notnull;
}

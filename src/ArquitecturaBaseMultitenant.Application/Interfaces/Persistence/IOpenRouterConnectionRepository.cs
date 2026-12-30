using ArquitecturaBaseMultitenant.Domain.Settings;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

/// <summary>Versión cero para el alta. El bloqueo incluye la ausencia inicial y dura hasta el commit.
/// Cada cambio confirmado avanza la versión, incluso si se vuelve a probar la misma clave.</summary>
public interface IOpenRouterConnectionRepository
{
    Task<(uint Version, PlatformOpenRouterConnection? Connection)> ReadAsync(CancellationToken ct);
    Task<(uint Version, PlatformOpenRouterConnection? Connection)> LockAsync(CancellationToken ct);
    void Set(PlatformOpenRouterConnection connection);
}

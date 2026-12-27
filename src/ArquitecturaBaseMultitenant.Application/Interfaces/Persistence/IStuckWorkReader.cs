using ArquitecturaBaseMultitenant.Application.Models.Platform;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

/// <summary>Devuelve el catálogo de colas instalado, sus pendientes agregados y las escuchas locales.</summary>
public interface IStuckWorkReader
{
    Task<StuckWorkRow> ReadAsync(StuckWorkWindow window, CancellationToken ct);
    DispatchHostRow Snapshot();
}

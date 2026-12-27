using ArquitecturaBaseMultitenant.Application.Models.Platform;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

/// <summary>Cada área aporta los pendientes que no se ven al revisar solamente sus mensajes.</summary>
public interface IWorkBacklogReader
{
    Task<WorkBacklogRow> ReadAsync(StuckWorkWindow window, CancellationToken ct);
}

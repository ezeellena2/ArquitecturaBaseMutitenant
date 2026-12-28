using ArquitecturaBaseMultitenant.Application.Models.Platform;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

/// <summary>Comparte la medición de las funciones entre Qué está trabado y la ficha del horario.</summary>
public interface IWorkSummaryReader
{
    Task<StuckWorkResponse> ReadAsync(CancellationToken ct);
}

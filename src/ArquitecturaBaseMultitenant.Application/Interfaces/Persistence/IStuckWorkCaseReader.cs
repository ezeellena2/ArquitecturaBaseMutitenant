using ArquitecturaBaseMultitenant.Application.Models.Platform;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

/// <summary>
/// Los casos de una función que lee su dato propio. Lo aporta el módulo dueño y parte siempre de una fila filtrada por la organización: entrar
/// en ella no alcanza, porque hay tablas globales. Una función sin lector muestra solo lo que dice la cola.
/// </summary>
public interface IStuckWorkCaseReader
{
    string FunctionKey { get; }

    /// <summary>Hasta <c>Window.Limit</c> casos, del más nuevo al más viejo. Un resultado dudoso ya conciliado no es un caso.</summary>
    Task<IReadOnlyList<WorkCaseRow>> ListAsync(Guid tenantId, StuckWorkWindow window, IReadOnlyCollection<Guid> reconciled, CancellationToken ct);

    Task<WorkCaseEvidenceRow?> FindAsync(Guid tenantId, Guid id, StuckWorkWindow window, IReadOnlyCollection<Guid> reconciled,
        int skipParts, int takeParts, CancellationToken ct);
}

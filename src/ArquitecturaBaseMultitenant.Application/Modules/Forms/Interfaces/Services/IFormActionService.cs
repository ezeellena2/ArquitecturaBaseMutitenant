using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;

/// <summary>
/// Las acciones de las respuestas, como trabajo del turno de cada organización (ADR 0080, KAN-700): según el estado de cada
/// fila, ejecutar, consultar una en duda o avisar una frenada. Consume también los sobres por ejecución que todavía publica la
/// versión anterior (ADR 0060), que solo despiertan la fila y el turno.
/// </summary>
public interface IFormActionService : IOrganizationTurnWork<ExecuteFormAction>,
    IQueuedMessageConsumer<ReconcileFormAction>, IQueuedMessageConsumer<NotifyStalledFormAction>
{
    /// <summary>
    /// El rescate: despierta hasta <paramref name="limit"/> acciones listas desde antes de <paramref name="readyBeforeUtc"/> que
    /// no esperan su turno y encola el turno del alcance activo si le queda algo pendiente y no tiene otro vigente.
    /// </summary>
    Task<Result> ResumeTurnAsync(DateTime readyBeforeUtc, int limit, CancellationToken ct);
}

using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;

/// <summary>
/// Las acciones de las respuestas, como trabajo del turno de cada organización (ADR 0080, KAN-700): según el estado de cada
/// fila, ejecutar, consultar una en duda o avisar una frenada. Consume también los sobres por ejecución que todavía publica la
/// versión anterior (ADR 0060), que solo despiertan la fila y el turno.
/// </summary>
public interface IFormActionService : IOrganizationTurnWork<ExecuteFormAction>,
    IQueuedMessageConsumer<ReconcileFormAction>, IQueuedMessageConsumer<NotifyStalledFormAction>;

using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

/// <summary>
/// El turno de una organización para las acciones de sus respuestas (ADR 0080, KAN-700): lo pendiente vive en
/// <c>FormActionExecutions</c> y el sobre lleva solo la organización y el id del turno (<see cref="IOrganizationTurnQueue"/>).
/// Según el estado de cada fila, el turno ejecuta la acción, consulta una en duda o avisa una frenada. Un sobre de la versión
/// anterior traía además la ejecución y no trae id: esta versión ignora lo primero al leerlo y lo atiende como turno solo si la
/// organización no tiene otro vigente (ADR 0060).
/// </summary>
public sealed record ExecuteFormAction(Guid? TenantId, Guid? TurnId = null) : IOrganizationTurnMessage;

/// <summary>
/// Sobre de la versión anterior (ADR 0060): esta versión ya no lo publica. Al llegar despierta la ejecución en la tabla y el
/// turno de su organización, sin consultar nada por su cuenta. Se borra un despliegue después.
/// </summary>
public sealed record ReconcileFormAction(Guid? TenantId, Guid ExecutionId) : IQueuedMessage;

/// <summary>
/// Sobre de la versión anterior (ADR 0060): esta versión ya no lo publica. Al llegar despierta la ejecución en la tabla y el
/// turno de su organización, sin avisar nada por su cuenta. Se borra un despliegue después.
/// </summary>
public sealed record NotifyStalledFormAction(Guid? TenantId, Guid ExecutionId) : IQueuedMessage;

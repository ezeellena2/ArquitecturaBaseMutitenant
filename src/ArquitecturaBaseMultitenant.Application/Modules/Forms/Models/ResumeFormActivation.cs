using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

/// <summary>
/// Continúa una habilitación de Formularios. Cada cursor nulo indica un recorrido terminado.
/// El primer aviso usa el UUID máximo. Las continuaciones anteriores mantienen su tope de publicaciones.
/// </summary>
public sealed record ResumeFormActivation(Guid? TenantId, DateTime ActivatedAtUtc, Guid? AfterPublicationId,
    Guid LastPublicationId, Guid? AfterActionId) : IQueuedMessage;

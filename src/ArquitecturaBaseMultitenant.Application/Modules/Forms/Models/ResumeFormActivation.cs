using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

/// <summary>
/// Continúa una habilitación de Formularios. Cada cursor nulo indica un recorrido terminado.
/// Las publicaciones tienen como tope el último ID observado al activar y las acciones, su fecha de creación.
/// </summary>
public sealed record ResumeFormActivation(Guid? TenantId, DateTime ActivatedAtUtc, Guid? AfterPublicationId,
    Guid LastPublicationId, Guid? AfterActionId) : IQueuedMessage;

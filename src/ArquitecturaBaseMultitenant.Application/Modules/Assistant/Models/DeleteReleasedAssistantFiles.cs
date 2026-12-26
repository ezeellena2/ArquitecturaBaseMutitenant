using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;

/// <summary>
/// Una conversación, un adjunto o una cuenta que se borró soltó archivos del Asistente, y hay que sacarlos del almacén (trabajo 19). Cuáles
/// son se lee al consumirla, de la tabla que se confirmó con el borrado.
/// </summary>
/// <param name="TenantId">La organización o el espacio personal; null, los de Plataforma.</param>
public sealed record DeleteReleasedAssistantFiles(Guid? TenantId) : IQueuedMessage;

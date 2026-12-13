using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

/// <summary>
/// El turno de una organización para bajar los archivos de su chat (ADR 0080): lo pendiente vive en
/// <c>WhatsAppChatFiles</c> y el sobre lleva solo la organización y el id del turno (<see cref="IOrganizationTurnQueue"/>).
/// Un sobre de la versión anterior traía además el chat y el mensaje y no trae id: esta versión ignora lo primero al leerlo y
/// lo atiende como turno solo si la organización no tiene otro vigente (0060).
/// </summary>
public sealed record DownloadChatMedia(Guid? TenantId, Guid? TurnId = null) : IOrganizationTurnMessage;

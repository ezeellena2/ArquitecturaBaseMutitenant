using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

/// <summary>
/// El turno de una organización para copiar los avisos de las acciones a las conversaciones vinculadas (ADR 0080, KAN-705): lo
/// pendiente son los avisos de <c>WhatsAppChatMessages</c> con su próxima vez, y el sobre lleva solo la organización y el id
/// del turno. Reemplaza al sobre por aviso <see cref="CopyWhatsAppFormActionNotice"/>, que esta versión ya no publica.
/// </summary>
public sealed record CopyWhatsAppFormActionNotices(Guid? TenantId, Guid? TurnId = null) : IOrganizationTurnMessage;

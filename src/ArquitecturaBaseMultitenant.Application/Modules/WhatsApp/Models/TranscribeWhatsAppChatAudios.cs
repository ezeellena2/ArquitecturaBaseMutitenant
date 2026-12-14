using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

/// <summary>
/// El turno de una organización para transcribir los audios de su chat, en su propia cola (ADR 0080, KAN-706): lo pendiente
/// son los audios de <c>WhatsAppChatMessages</c> con su próxima vez, y el sobre lleva solo la organización y el id del turno.
/// Reemplaza al sobre por audio <see cref="TranscribeWhatsAppChatAudio"/>, que esta versión ya no publica.
/// </summary>
public sealed record TranscribeWhatsAppChatAudios(Guid? TenantId, Guid? TurnId = null) : IOrganizationTurnMessage;

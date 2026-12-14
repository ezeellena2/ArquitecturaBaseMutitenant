using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

/// <summary>
/// Un audio del chat que espera su transcripción. Como sobre es el de la versión anterior (uno por audio, ADR 0060): esta
/// versión ya no lo publica y, si llega uno, lo atiende igual.
/// </summary>
public sealed record TranscribeWhatsAppChatAudio(Guid? TenantId, Guid ChatId, Guid MessageId) : IQueuedMessage;

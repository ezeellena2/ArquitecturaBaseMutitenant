using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

/// <summary>Señal de archivo disponible o de descarga terminada sin archivo, sin contenido del chat.</summary>
public sealed record TranscribeWhatsAppChatAudio(Guid? TenantId, Guid ChatId, Guid MessageId) : IQueuedMessage;

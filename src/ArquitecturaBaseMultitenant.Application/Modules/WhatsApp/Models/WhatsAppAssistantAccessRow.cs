namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

/// <summary>Identidad y consentimiento del intento. Un nuevo permiso no reanuda lo que se había cortado.</summary>
internal sealed record WhatsAppAssistantGrant(Guid TenantId, Guid ChatId, Guid UserId, Guid PeriodId, Guid PhoneId, DateTime AllowedAtUtc);

/// <summary>Lectura actual de un chat de Internos y su teléfono verificado. Sin contenido de mensajes.</summary>
internal sealed record WhatsAppAssistantAccessRow(WhatsAppAssistantGrant Grant, bool TakenOrRequested, bool Coexistence);

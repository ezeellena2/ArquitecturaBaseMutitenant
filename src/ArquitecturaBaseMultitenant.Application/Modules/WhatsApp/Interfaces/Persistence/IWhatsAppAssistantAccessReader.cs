using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;

/// <summary>Relee el chat y el permiso del teléfono en la organización actual. Nunca usa la identidad del modelo.</summary>
internal interface IWhatsAppAssistantAccessReader
{
    Task<WhatsAppAssistantAccessRow?> FindAsync(Guid chatId, CancellationToken ct);
}

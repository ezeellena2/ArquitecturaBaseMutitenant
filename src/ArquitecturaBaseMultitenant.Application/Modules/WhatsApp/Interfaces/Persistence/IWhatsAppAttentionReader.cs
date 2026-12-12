using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;

/// <summary>Configuración de las bandejas, sin cambios de atención ni mensajes.</summary>
public interface IWhatsAppAttentionReader
{
    Task<WhatsAppAttentionSettingsRow> ReadAsync(CancellationToken ct);
}

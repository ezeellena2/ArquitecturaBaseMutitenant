namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;

/// <summary>El mismo corte efectivo para leer, descargar y purgar el contenido del chat.</summary>
public interface IWhatsAppChatRetentionPolicy
{
    Task<DateTime> CutoffUtcAsync(bool platform, DateTime nowUtc, CancellationToken ct);
}

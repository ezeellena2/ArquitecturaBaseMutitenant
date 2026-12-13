using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.WhatsApp;

/// <summary>
/// Cuándo se pidió por última vez sincronizar las plantillas de una cuenta de WhatsApp: global, como sus estados. Lo escribe
/// solo su reclamo en SQL, así abrir la pantalla muchas veces pide una sola sincronización (KAN-703).
/// </summary>
public sealed class WhatsAppTemplateRefresh : Entity
{
    private WhatsAppTemplateRefresh() { }

    public string WabaId { get; private set; } = string.Empty;
    public DateTime RequestedAtUtc { get; private set; }
}

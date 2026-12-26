using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

/// <summary>
/// Señal de Plataforma. Una cuenta puede recibir en varias organizaciones. Sin cuenta ni organización, recupera por páginas
/// las bandejas con esperas o marcas que quedaron sin señal durante el despliegue.
/// </summary>
public sealed record RecheckWhatsAppWaitingNotices(Guid? AccountId = null, Guid? OrganizationId = null,
    Guid? After = null, Guid? TenantId = null) : IQueuedMessage;

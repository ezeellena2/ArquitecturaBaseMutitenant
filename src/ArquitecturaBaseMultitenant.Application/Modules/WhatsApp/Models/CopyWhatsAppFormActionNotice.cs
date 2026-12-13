using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

/// <summary>
/// Un aviso de una acción que se copia a la conversación vinculada. Como sobre es el de la versión anterior (uno por aviso,
/// ADR 0060): esta versión ya no lo publica y, si llega uno, lo atiende igual.
/// </summary>
public sealed record CopyWhatsAppFormActionNotice(Guid? TenantId, Guid MessageId) : IQueuedMessage;

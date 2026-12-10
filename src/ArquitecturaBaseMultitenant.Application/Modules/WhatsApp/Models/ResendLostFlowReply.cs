using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

/// <summary>Recibo sin contenido de una respuesta de formulario que Meta no pudo entregar (decisión 300).</summary>
public sealed record ResendLostFlowReply(Guid? TenantId, Guid ReceiptMessageId) : IQueuedMessage;

using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

/// <summary>
/// Recibo sin contenido de una respuesta de formulario que Meta no pudo entregar (decisión 300). El reenvío avanza por tramos
/// (KAN-704): la continuación lleva la última sesión revisada (<see cref="AfterSentAtUtc"/> y <see cref="AfterSessionId"/>);
/// sin ellas, empieza por la primera.
/// </summary>
public sealed record ResendLostFlowReply(Guid? TenantId, Guid ReceiptMessageId, DateTime? AfterSentAtUtc = null,
    Guid? AfterSessionId = null) : IQueuedMessage;

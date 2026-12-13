using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

/// <summary>Verifica y entrega el vínculo al archivo después del commit del chat.</summary>
public sealed record PrepareWhatsAppFormDocument(Guid? TenantId, Guid ChatId, Guid MessageId) : IQueuedMessage;

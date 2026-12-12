using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

public sealed record CopyWhatsAppFormActionNotice(Guid? TenantId, Guid MessageId) : IQueuedMessage;

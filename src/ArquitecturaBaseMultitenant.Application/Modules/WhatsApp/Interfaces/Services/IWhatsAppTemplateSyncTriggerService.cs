using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;

/// <summary>Consume el pedido de sincronizar las plantillas de una organización o de Plataforma (KAN-703).</summary>
public interface IWhatsAppTemplateSyncTriggerService : IQueuedMessageConsumer<SyncWhatsAppTemplates>;

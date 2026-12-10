using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;

/// <summary>Reenvía los formularios que siguen abiertos tras una respuesta con adjuntos que Meta no entregó.</summary>
public interface IWhatsAppFlowReplyLossService : IQueuedMessageConsumer<ResendLostFlowReply>;

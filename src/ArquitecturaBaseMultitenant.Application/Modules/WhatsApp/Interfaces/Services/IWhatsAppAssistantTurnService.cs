using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;

internal interface IWhatsAppAssistantTurnService : IQueuedMessageConsumer<RunWhatsAppAssistantTurn>
{
}

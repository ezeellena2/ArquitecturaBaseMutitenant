using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;

/// <summary>Atiende el botón que tocó un empleado: guarda en su nombre lo que le había mostrado su Asistente y le contesta qué pasó.</summary>
public interface IWhatsAppPersonActionService : IQueuedMessageConsumer<SaveWhatsAppAssistantAction>;

using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;

/// <summary>Consume el disparo puntual <see cref="CheckWhatsAppFlowDeprecation"/> en el alcance de su organización (KAN-440).</summary>
public interface IWhatsAppFlowDeprecationTriggerService : IQueuedMessageConsumer<CheckWhatsAppFlowDeprecation>;

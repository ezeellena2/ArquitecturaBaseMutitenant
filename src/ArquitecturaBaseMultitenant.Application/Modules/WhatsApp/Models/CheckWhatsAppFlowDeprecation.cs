using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

/// <summary>
/// Disparo puntual sin datos personales (<c>whatsapp.check-flow-deprecation</c>, KAN-440) agendado en el transporte RabbitMQ al publicar
/// o retirar una versión de formulario por puerto neutral.
/// </summary>
public sealed record CheckWhatsAppFlowDeprecation(Guid? TenantId) : IQueuedMessage;

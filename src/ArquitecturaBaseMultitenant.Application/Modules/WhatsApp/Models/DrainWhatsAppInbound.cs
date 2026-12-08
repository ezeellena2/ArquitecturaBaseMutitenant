using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

/// <summary>
/// Señal sin datos personales (<c>whatsapp.drain-inbound</c>, <c>runsAsPlatform</c>, ADR 0076 §4 y KAN-423) que despierta
/// el drenaje de la cola de entrada de WhatsApp en la cola <c>work</c>.
/// </summary>
public sealed record DrainWhatsAppInbound(Guid? TenantId = null) : IQueuedMessage;

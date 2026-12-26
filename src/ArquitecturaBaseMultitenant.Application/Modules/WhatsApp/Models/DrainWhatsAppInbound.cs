using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

/// <summary>
/// Señal sin datos personales (<c>whatsapp.drain-inbound</c>, <c>runsAsPlatform</c>, ADR 0076 §4 y KAN-423) que despierta
/// el drenaje de la cola <c>whatsappinbound</c>. Con una organización y un plazo retoma lo que esa organización tiene aplazado, porque se
/// reactivó el módulo o porque está en pausa (E10-H, K1): si algo vence más adelante dentro del plazo, la señal vuelve para esa hora. La
/// reserva de cada entrada sigue resolviendo su ámbito desde el canal persistido.
/// </summary>
public sealed record DrainWhatsAppInbound(Guid? TenantId = null, Guid? ReactivatedOrganizationId = null,
    DateTime? ResumeUntilUtc = null) : IQueuedMessage;

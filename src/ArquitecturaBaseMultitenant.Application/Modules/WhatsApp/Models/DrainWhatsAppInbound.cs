using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

/// <summary>
/// Señal sin datos personales (<c>whatsapp.drain-inbound</c>, <c>runsAsPlatform</c>, ADR 0076 §4 y KAN-423) que despierta
/// el drenaje de la cola <c>whatsappinbound</c>. Al reactivar, la organización solo acota la búsqueda del
/// próximo aplazamiento. La reserva de cada entrada sigue resolviendo su ámbito desde el canal persistido.
/// </summary>
public sealed record DrainWhatsAppInbound(Guid? TenantId = null, Guid? ReactivatedOrganizationId = null,
    DateTime? ResumeUntilUtc = null) : IQueuedMessage;

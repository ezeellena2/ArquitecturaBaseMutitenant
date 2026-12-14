using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

/// <summary>
/// Una ráfaga de un chat: la describe el turno del asistente al atenderla. Como sobre es el de la versión anterior (uno por
/// ráfaga, ADR 0060): esta versión ya no lo publica y, si llega uno, lo atiende igual.
/// </summary>
public sealed record RunWhatsAppAssistantTurn(Guid? TenantId, Guid ChatId, Guid MessageId, DateTime DueAtUtc, bool Manual = false) : IQueuedMessage
{
    public Guid? AgentId { get; init; }
}

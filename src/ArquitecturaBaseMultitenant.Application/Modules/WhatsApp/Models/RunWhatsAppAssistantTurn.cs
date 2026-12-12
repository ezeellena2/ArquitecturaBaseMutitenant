using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

/// <summary>Referencia durable del turno, sin texto de conversación ni datos de contacto.</summary>
public sealed record RunWhatsAppAssistantTurn(Guid? TenantId, Guid ChatId, Guid MessageId, DateTime DueAtUtc, bool Manual = false) : IQueuedMessage
{
    public Guid? AgentId { get; init; }
}

using ArquitecturaBaseMultitenant.Domain.Assistant;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;

/// <summary>Binding de un trabajo de canal sellado, leído globalmente para cerrar exclusivamente su contabilidad.</summary>
public sealed record AssistantChannelExpiryRow(Guid TurnId, Guid TenantId, Guid ChannelId, Guid ConversationId)
{
    internal AssistantFinancialBinding Binding => new(null, Domain.Users.Access.Business, TenantId, ChannelId, ConversationId);
}

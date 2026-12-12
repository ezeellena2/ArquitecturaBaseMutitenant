using ArquitecturaBaseMultitenant.Application.Models.Conversations;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;

internal readonly record struct AssistantChannelWorkIdentity(Guid TurnId, Guid ChannelId, Guid ChannelConversationId, string? TraceParent = null)
{
    internal static AssistantChannelWorkIdentity From(ConversationTurn turn) =>
        new(turn.TurnId, turn.ChannelId, turn.ChannelConversationId, turn.TraceParent);
}

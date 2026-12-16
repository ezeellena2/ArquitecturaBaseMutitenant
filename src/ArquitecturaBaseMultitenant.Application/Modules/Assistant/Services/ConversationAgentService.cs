using ArquitecturaBaseMultitenant.Application.Common.Conversations;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

internal sealed class ConversationAgentService(AssistantChannelContextResolver context, IChannelCapabilityReadOnlyScope readOnly,
    AssistantChannelExecutionRequester runtime, ITenantContext tenant, TimeProvider clock, ILogger<ConversationAgentService> logger) : IAssistantConversationChannelService
{
    public Task<Result<ConversationProposal>> ProposeAsync(ConversationTurn turn, CancellationToken ct) =>
        OperationLog.RunAsync<ConversationProposal>(logger, clock, "AssistantChannelPropose", () => ProposeCoreAsync(turn, false, ct));

    public Task<Result<string>> SuggestReplyAsync(ConversationTurn turn, CancellationToken ct) =>
        OperationLog.RunAsync<string>(logger, clock, "AssistantChannelSuggest", async () =>
        {
            var suggested = await ProposeCoreAsync(turn with
            {
                AllowedActions = turn.AllowedActions.Where(item => item.Kind is ConversationActionKind.AnswerFromKnowledge
                    or ConversationActionKind.ExactReply or ConversationActionKind.Ignore).ToArray(),
            }, true, ct);
            if (suggested.IsFailure) return suggested.Error;
            return suggested.Value.Actions.FirstOrDefault(action => !string.IsNullOrWhiteSpace(action.Reply))?.Reply
                ?? string.Empty;
        });

    private async Task<Result<ConversationProposal>> ProposeCoreAsync(ConversationTurn turn, bool manual, CancellationToken ct)
    {
        var oldestUtc = clock.GetUtcNow().UtcDateTime.AddHours(-24);
        var window = AssistantChannelTurnBuilder.StableMessages(turn.Messages.Where(message => message.AtUtc > oldestUtc).ToArray(), turn.TurnId);
        if (turn.TurnId == Guid.Empty || turn.ChannelId == Guid.Empty || turn.ChannelConversationId == Guid.Empty
            || tenant.TenantId is not { } tenantId || !window.Any(message => message.IsIncoming))
            return AssistantErrors.TurnNotFound;
        turn = turn with { Messages = window };
        var place = await context.ReadAsync(ct);
        if (place is null) return ConversationAgentErrors.Unavailable;
        var agent = await readOnly.RunForChannelAsync<IConversationAgentReader, Result<ConversationAgentConfig>>(
            (reader, token) => reader.GetRuntimeAsync(turn.AgentId, token), ct);
        if (agent.IsFailure) return agent.Error;
        if (agent.Value.Profile is null) return AssistantChannelProposalPolicy.Ignore;
        var allowed = turn.AllowedActions.Where(action => ConversationCasePolicy.Allows(agent.Value, turn.Inbox, action.Kind)).ToArray();
        if (allowed.Length == 0) return AssistantChannelProposalPolicy.Ignore;
        turn = turn with { AllowedActions = allowed };

        var binding = new AssistantFinancialBinding(null, Access.Business, tenantId, turn.ChannelId, turn.ChannelConversationId);
        return await runtime.ExecuteAsync(turn, binding, place, agent.Value, manual, ct);
    }
}

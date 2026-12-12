using ArquitecturaBaseMultitenant.Application.Common.Conversations;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.AI;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

internal sealed record AssistantAgentSimulationInput(ConversationTurn Turn, AssistantRequestPlace Place, AssistantChannelModel Model,
    IReadOnlyList<ChatMessage> Messages)
{
    public override string ToString() => nameof(AssistantAgentSimulationInput);
}

internal sealed class AssistantAgentSimulationBuilder(AssistantChannelContextResolver context, AssistantChannelModelPolicy models,
    AssistantChannelTurnBuilder builder, ICapabilityReadOnlyScope readOnly, TimeProvider clock)
{
    internal async Task<Result<AssistantAgentSimulationInput>> PrepareAsync(ConversationAgentConfig config, ConversationAgentTest test, CancellationToken ct)
    {
        var place = await context.ReadAsync(ct);
        if (place is null) return AssistantErrors.ChannelUnavailable;
        var configured = await models.ResolveAsync(ct);
        if (configured.IsFailure) return configured.Error.Code == ConversationAgentErrors.UnavailableCode
            ? AssistantErrors.ChannelUnavailable : configured.Error;
        var candidates = await readOnly.RunAsync<IStructuredFormSource, IReadOnlyList<StructuredFormOfferCandidate>>(
            (source, token) => source.ListPreviewOfferCandidatesAsync(test.Inbox, token), ct);
        var now = clock.GetUtcNow().UtcDateTime;
        var turn = new ConversationTurn(Guid.NewGuid(), Guid.Empty, Guid.Empty,
            new(test.Inbox == StructuredConversationInbox.Customers ? StructuredRecipientKind.Contact : StructuredRecipientKind.Member, null, null),
            test.Inbox, test.Messages.Select((message, index) => new ConversationTurnMessage(Guid.NewGuid(), now.AddTicks(index),
                true, ConversationInputKind.Text, message)).ToArray(), candidates, [],
            Enum.GetValues<ConversationActionKind>().Where(kind => ConversationCasePolicy.Allows(config, test.Inbox, kind))
                .Select(kind => new ConversationAllowedAction(kind, string.Empty)).ToArray());
        var messages = await builder.BuildAsync(turn, config, place, now, ct);
        return new AssistantAgentSimulationInput(turn, place, configured.Value, messages);
    }
}

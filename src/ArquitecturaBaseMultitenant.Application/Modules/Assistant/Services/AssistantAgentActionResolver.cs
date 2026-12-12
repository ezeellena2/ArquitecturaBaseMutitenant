using ArquitecturaBaseMultitenant.Application.Common.Conversations;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.Features;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

internal sealed class AssistantAgentActionResolver(IAssistantAgentSnapshotReader snapshots, IAssistantAgentLimitsReader settings) : IConversationAgentActionReader, IConversationAgentConfigurationPolicy
{
    public async Task<ConversationAgentActionRow> ReadAsync(CancellationToken ct)
    {
        var rows = await snapshots.ReadAsync(ct);
        var platform = await settings.ReadMaximumsAsync(ct);
        ModuleLimitCeiling Limit(string key, int maximum) => new(key, maximum, null)
        {
            Default = AssistantModuleLimitContributor.Definitions.Single(item => item.Key == key).Default,
        };
        var ceilings = new AssistantAgentDefinitionBuilder.LimitCeilings(
            Limit(AssistantModuleLimitContributor.ReplyLengthKey, platform?.ReplyLength ?? AssistantAgentLimits.PlatformReplyLength),
            Limit(AssistantModuleLimitContributor.RepliesPerDayKey, platform?.RepliesPerDay ?? AssistantAgentLimits.PlatformRepliesPerDay),
            Limit(AssistantModuleLimitContributor.FormOffersPerDayKey, platform?.FormOffersPerDay ?? AssistantAgentLimits.MaxCount));
        return new(AssistantAgentDefinitionBuilder.Build(rows.Agent, rows.Knowledge, ceilings, false));
    }

    public Error? Validate(ConversationAgentConfig request) => request.Maximums is { } c
        ? AssistantAgentPolicy.Validate(request, new(c.MaxReplyLength, c.MaxRepliesPerDay, c.MaxFormOffersPerDay, null))
        : AssistantAgentErrors.Invalid;
}

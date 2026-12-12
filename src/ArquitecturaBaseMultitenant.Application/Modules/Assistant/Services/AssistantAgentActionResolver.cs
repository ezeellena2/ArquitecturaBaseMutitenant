using ArquitecturaBaseMultitenant.Application.Common.Conversations;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Resources;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.Features;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

internal sealed class AssistantAgentActionResolver(IAssistantAgentSnapshotReader snapshots, IAssistantAgentLimitsReader settings) : IConversationAgentActionReader, IConversationAgentConfigurationPolicy
{
    public async Task<ConversationAgentActionRow?> ReadAsync(Guid id, CancellationToken ct)
    {
        var rows = await snapshots.ReadAsync(id, ct);
        if (rows.Agent is not { } agent) return null;
        var platform = await settings.ReadMaximumsAsync(ct);
        ModuleLimitCeiling Limit(string key, int maximum) => new(key, maximum, null)
        {
            Default = AssistantModuleLimitContributor.Definitions.Single(item => item.Key == key).Default,
        };
        var ceilings = new AssistantAgentDefinitionBuilder.LimitCeilings(
            Limit(AssistantModuleLimitContributor.ReplyLengthKey, platform?.ReplyLength ?? AssistantAgentLimits.PlatformReplyLength),
            Limit(AssistantModuleLimitContributor.RepliesPerDayKey, platform?.RepliesPerDay ?? AssistantAgentLimits.PlatformRepliesPerDay),
            Limit(AssistantModuleLimitContributor.FormOffersPerDayKey, platform?.FormOffersPerDay ?? AssistantAgentLimits.MaxCount));
        var config = AssistantAgentDefinitionBuilder.Build(agent, rows.Knowledge, ceilings, false);
        return new(config with { Identity = DisplayIdentity(new(agent.Id, agent.Name, agent.IsPrimary, agent.IsActive)) });
    }

    public async Task<PagedResult<ConversationAgentActionTargetRow>> ListAsync(ConversationAgentListRequest request, CancellationToken ct) =>
        (await snapshots.ListTargetsAsync(request, ct)).Map(identity =>
            identity.Name.Length == 0 ? identity with { Name = AssistantTexts.Get("Assistant.Agent.DefaultName") } : identity);

    private static ConversationAgentIdentity DisplayIdentity(ConversationAgentIdentity identity) =>
        identity.Name.Length == 0 ? identity with { Name = AssistantTexts.Get("Assistant.Agent.DefaultName") } : identity;

    public Error? Validate(ConversationAgentConfig request) => request.Maximums is { } c
        ? AssistantAgentPolicy.Validate(request, new(c.MaxReplyLength, c.MaxRepliesPerDay, c.MaxFormOffersPerDay, null))
        : AssistantAgentErrors.Invalid;
}

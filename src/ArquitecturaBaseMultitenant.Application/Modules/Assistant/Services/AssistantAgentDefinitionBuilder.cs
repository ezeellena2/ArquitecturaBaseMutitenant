using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.Features;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Resources;
using ArquitecturaBaseMultitenant.Domain.Assistant;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

internal static class AssistantAgentDefinitionBuilder
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    internal static ConversationAgentConfig Build(AssistantAgent? agent, AssistantKnowledge? knowledge, LimitCeilings ceilings, bool runtime)
    {
        var choices = agent is null ? null : JsonSerializer.Deserialize<ConversationAgentLimits>(agent.Limits, Json);
        var selected = new ConversationAgentLimits(ceilings.For(choices?.Customers, runtime), ceilings.For(choices?.Internal, runtime));
        var cases = ConversationCasePolicy.KeepFallback(ReadCases(agent));
        cases[^1] = cases[^1] with { Name = AssistantTexts.Get("Assistant.Agent.Fallback") };
        return new ConversationAgentConfig(
            agent?.Profile is { } profile ? JsonSerializer.Deserialize<ConversationAgentProfile>(profile, Json) : null,
            cases,
            selected, agent?.Version ?? 0,
            knowledge is null ? null : JsonSerializer.Deserialize<ConversationAgentKnowledge>(knowledge.Sections, Json), knowledge?.Version)
        {
            Maximums = new(ceilings.Maximums.MaxReplyLength, ceilings.Maximums.RepliesPerDay, ceilings.Maximums.FormOffersPerDay),
        };
    }

    internal static ConversationAgentCase[] ReadCases(AssistantAgent? agent) =>
        agent is null ? [] : JsonSerializer.Deserialize<ConversationAgentCase[]>(agent.Cases, Json) ?? [];

    internal sealed record LimitCeilings(ModuleLimitCeiling Length, ModuleLimitCeiling Replies, ModuleLimitCeiling Offers)
    {
        internal ConversationAgentInboxLimits Maximums => new(Length.Count!.Value, Replies.Count!.Value, Offers.Count!.Value, null);

        internal ConversationAgentInboxLimits For(ConversationAgentInboxLimits? value, bool runtime) =>
            (value ?? new ConversationAgentInboxLimits(0, 0, 0, null)) with
            {
                MaxReplyLength = Select(Length, value?.MaxReplyLength, runtime),
                RepliesPerDay = Select(Replies, value?.RepliesPerDay, runtime),
                FormOffersPerDay = Select(Offers, value?.FormOffersPerDay, runtime),
            };

        private static int Select(ModuleLimitCeiling ceiling, int? value, bool runtime)
        {
            var stored = value is > 0 ? value : null;
            return runtime || stored is null ? ceiling.Effective(stored) : stored.Value;
        }
    }
}

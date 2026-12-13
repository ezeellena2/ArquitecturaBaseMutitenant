using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;

namespace ArquitecturaBaseMultitenant.Application.Common.Conversations;

/// <summary>Casos que el canal puede proponer y volver a comprobar antes de aplicar la acción.</summary>
public static class ConversationCasePolicy
{
    public static Guid FallbackCaseId { get; } = new("00000000-0000-0000-0000-000000000023");

    public static ConversationAgentInboxLimits LimitsFor(ConversationAgentConfig config, StructuredConversationInbox inbox) =>
        inbox == StructuredConversationInbox.Internal ? config.Limits.Internal : config.Limits.Customers;

    public static bool Allows(ConversationAgentConfig config, StructuredConversationInbox inbox, ConversationActionKind kind) =>
        LimitsFor(config, inbox).AllowedActions is not { } allowed || allowed.Contains(kind);

    internal static ConversationAgentCase[] KeepFallback(IReadOnlyList<ConversationAgentCase> cases, ConversationAgentCase? previous = null)
    {
        var ordered = cases.Where(item => item.IsFallback != true).OrderBy(item => item.Position).ThenBy(item => item.Id)
            .Select((item, position) => item with { Position = position }).ToArray();
        var definition = cases.FirstOrDefault(item => item.IsFallback == true)?.Action ?? previous?.Action
            ?? new ConversationCaseAction(ConversationActionKind.Ignore, null, null, null);
        var fallback = new ConversationAgentCase(FallbackCaseId, string.Empty, string.Empty, ConversationCaseAudience.Both,
            ConversationInputKind.Any, definition, ordered.Length, true)
        { IsFallback = true };
        return [.. ordered, fallback];
    }

    public static IEnumerable<ConversationAgentCase> WithOfferedForms(IEnumerable<ConversationAgentCase> cases,
        IReadOnlyList<StructuredFormOfferCandidate> candidates)
    {
        var formIds = candidates.Select(candidate => candidate.DefinitionId).ToHashSet();
        foreach (var item in cases)
        {
            if (item.Action.Kind == ConversationActionKind.OfferForm
                && (item.Action.FormId is not { } formId || !formIds.Contains(formId))) continue;
            if (item.Action.Kind != ConversationActionKind.AskButtons)
            {
                yield return item;
                continue;
            }
            var buttons = item.Action.Buttons?.Where(button => button.FormId is not { } target || formIds.Contains(target)).ToArray();
            if (buttons is { Length: > 0 }) yield return item with { Action = item.Action with { Buttons = buttons } };
        }
    }

    public static ConversationAgentCase[] ActiveCases(ConversationAgentConfig config, StructuredConversationInbox inbox, ConversationInputKind? input) =>
        [.. config.Cases.Where(item => item.Active && Allows(config, inbox, item.Action.Kind) && AppliesToInput(item, input)
                && (item.Audience == ConversationCaseAudience.Both
                    || (item.Audience == ConversationCaseAudience.Customers && inbox == StructuredConversationInbox.Customers)
                    || (item.Audience == ConversationCaseAudience.Internal && inbox == StructuredConversationInbox.Internal)))
            .OrderBy(item => item.IsFallback == true).ThenBy(item => item.Position).ThenBy(item => item.Id)];

    private static bool AppliesToInput(ConversationAgentCase item, ConversationInputKind? input) =>
        item.Input == input || item.Input == ConversationInputKind.Any &&
            (input != ConversationInputKind.Document || item.IsFallback == true);
}

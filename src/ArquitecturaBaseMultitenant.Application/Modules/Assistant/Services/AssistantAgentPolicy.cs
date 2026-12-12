using ArquitecturaBaseMultitenant.Application.Common.Conversations;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

internal static class AssistantAgentPolicy
{
    internal static Error? Validate(ConversationAgentConfig request, ConversationAgentInboxLimits maximums)
    {
        if (request.Profile is { } profile)
        {
            var fields = new (string Name, string? Value, int Max)[]
            {
                ("name", profile.Name, TextLimits.OrganizationName),
                ("presentation", profile.Presentation, TextLimits.LongText),
                ("tone", profile.Tone, TextLimits.LongText),
                ("scope", profile.Scope, TextLimits.LongText),
                ("boundaries", profile.Boundaries, TextLimits.LongText),
                ("unknownResponse", profile.UnknownResponse, AssistantAgentLimits.MaxReplyLength),
                ("handoffMessage", profile.HandoffMessage, AssistantAgentLimits.MaxReplyLength),
            };
            foreach (var (name, value, max) in fields)
                if (!Fits(value, max) || (name == "name" && string.IsNullOrWhiteSpace(value)))
                    return Invalid($"profile.{name}");
        }

        if (request.Cases is not { Count: <= AssistantAgentLimits.MaxCases + 1 }) return Invalid("cases");
        if (request.Limits is null) return Invalid("limits");
        var seen = new HashSet<Guid>();
        var positions = new HashSet<int>();
        var hasFallback = false;
        for (var index = 0; index < request.Cases.Count; index++)
        {
            var item = request.Cases[index];
            var path = $"cases[{index}]";
            if (item is null || item.Id == Guid.Empty || !seen.Add(item.Id)) return Invalid($"{path}.id");
            if (!ValidAction(item.Action)) return Invalid($"{path}.action");
            if (item.IsFallback == true)
            {
                if (hasFallback) return Invalid($"{path}.isFallback");
                hasFallback = true;
                continue;
            }
            if (item.Id == ConversationCasePolicy.FallbackCaseId) return Invalid($"{path}.id");
            if (item.Position < 0 || !positions.Add(item.Position)) return Invalid($"{path}.position");
            if (string.IsNullOrWhiteSpace(item.Name) || !Fits(item.Name, TextLimits.OrganizationName)) return Invalid($"{path}.name");
            if (string.IsNullOrWhiteSpace(item.When) || !Fits(item.When, TextLimits.LongText)) return Invalid($"{path}.when");
            if (!Enum.IsDefined(item.Audience)) return Invalid($"{path}.audience");
            if (!Enum.IsDefined(item.Input)) return Invalid($"{path}.input");
        }

        if (request.Cases.Count - (hasFallback ? 1 : 0) > AssistantAgentLimits.MaxCases) return Invalid("cases");
        return ValidateLimits(request.Limits, maximums)
            ?? (request.Knowledge is { } knowledge ? ValidateKnowledge(knowledge) : null);
    }

    private static bool ValidAction(ConversationCaseAction? action)
    {
        if (action is null) return false;
        if (action.Kind != ConversationActionKind.OfferForm && action.FormId is not null) return false;
        if (action.Kind is not (ConversationActionKind.ExactReply or ConversationActionKind.AskButtons) && !string.IsNullOrEmpty(action.Text)) return false;
        if (action.Kind != ConversationActionKind.AskButtons && action.Buttons is { Count: > 0 }) return false;
        return action.Kind switch
        {
            ConversationActionKind.OfferForm => action.FormId is { } id && id != Guid.Empty,
            ConversationActionKind.ExactReply => !string.IsNullOrWhiteSpace(action.Text)
                && Fits(action.Text, AssistantAgentLimits.MaxReplyLength),
            ConversationActionKind.AskButtons => Fits(action.Text, AssistantAgentLimits.MaxReplyLength) && ValidButtons(action.Buttons),
            ConversationActionKind.AnswerFromKnowledge or ConversationActionKind.Handoff or ConversationActionKind.Ignore => true,
            _ => false,
        };
    }

    private static bool ValidButtons(IReadOnlyList<ConversationCaseButton>? buttons) =>
        buttons is { Count: >= 1 and <= AssistantAgentLimits.MaxButtons }
        && buttons.All(button => button is not null && !string.IsNullOrWhiteSpace(button.Id)
            && button.FormId != Guid.Empty && Fits(button.Id, TextLimits.ShortName)
            && !string.IsNullOrWhiteSpace(button.Text) && Fits(button.Text, TextLimits.ShortCode))
        && buttons.Select(button => button.Id).Distinct(StringComparer.Ordinal).Count() == buttons.Count;

    internal static Error? ValidateLimits(ConversationAgentLimits limits, ConversationAgentInboxLimits maximums) =>
        ValidateInbox(limits.Customers, maximums, "limits.customers")
        ?? ValidateInbox(limits.Internal, maximums, "limits.internal");

    private static ValidationError? ValidateInbox(ConversationAgentInboxLimits? value, ConversationAgentInboxLimits maximums, string path)
    {
        if (value is null) return Invalid(path);
        if (value.MaxReplyLength is < AssistantAgentLimits.MinReplyLength or > AssistantAgentLimits.MaxReplyLength
            || value.MaxReplyLength > maximums.MaxReplyLength) return Invalid($"{path}.maxReplyLength");
        if (value.RepliesPerDay is < AssistantAgentLimits.MinCount or > AssistantAgentLimits.MaxCount
            || value.RepliesPerDay > maximums.RepliesPerDay) return Invalid($"{path}.repliesPerDay");
        if (value.FormOffersPerDay is < AssistantAgentLimits.MinCount or > AssistantAgentLimits.MaxCount
            || value.FormOffersPerDay > maximums.FormOffersPerDay) return Invalid($"{path}.formOffersPerDay");
        if (value.ReofferDeclinedAfterDays is < AssistantAgentLimits.MinCount or > AssistantAgentLimits.MaxReofferDays)
            return Invalid($"{path}.reofferDeclinedAfterDays");
        if (!Fits(value.RestrictedTopics, TextLimits.LongText)) return Invalid($"{path}.restrictedTopics");
        if (!Fits(value.ForbiddenPromises, TextLimits.LongText)) return Invalid($"{path}.forbiddenPromises");
        return value.AllowedActions is { } allowed && (allowed.Any(kind => !Enum.IsDefined(kind)) || allowed.Distinct().Count() != allowed.Count)
            ? Invalid($"{path}.allowedActions") : null;
    }

    internal static Error? ValidateKnowledge(ConversationAgentKnowledge knowledge)
    {
        if (knowledge.Business is null) return InvalidKnowledge("knowledge.business");
        if (knowledge.Location is null) return InvalidKnowledge("knowledge.location");
        if (knowledge.Hours is null) return InvalidKnowledge("knowledge.hours");
        if (knowledge.Faq is null) return InvalidKnowledge("knowledge.faq");
        if (!Fits(knowledge.Business.Name, TextLimits.OrganizationName)) return InvalidKnowledge("knowledge.business.name");
        if (!Fits(knowledge.Business.Description, 1000)) return InvalidKnowledge("knowledge.business.description");
        var location = knowledge.Location;
        if (!Enum.IsDefined(location.Kind)) return InvalidKnowledge("knowledge.location.kind");
        var locationFields = new (string Name, string? Value)[] { ("address", location.Address), ("reference", location.Reference), ("area", location.Area) };
        foreach (var (name, value) in locationFields)
            if (!Fits(value, TextLimits.Description)) return InvalidKnowledge($"knowledge.location.{name}");
        if (!Fits(knowledge.Products, 2000)) return InvalidKnowledge("knowledge.products");
        if (!Fits(knowledge.Policies, 2000)) return InvalidKnowledge("knowledge.policies");
        if (knowledge.Faq.Count > AssistantAgentLimits.MaxFaq) return InvalidKnowledge("knowledge.faq");
        var ids = new HashSet<Guid>();
        for (var i = 0; i < knowledge.Faq.Count; i++)
        {
            var faq = knowledge.Faq[i];
            var path = $"knowledge.faq[{i}]";
            if (faq is null || faq.Id == Guid.Empty || !ids.Add(faq.Id)) return InvalidKnowledge($"{path}.id");
            if (string.IsNullOrWhiteSpace(faq.Question) || !Fits(faq.Question, 200)) return InvalidKnowledge($"{path}.question");
            if (string.IsNullOrWhiteSpace(faq.Answer) || !Fits(faq.Answer, 1000)) return InvalidKnowledge($"{path}.answer");
        }

        return AssistantAgentHoursPolicy.FindInvalidPath(knowledge.Hours) is { } invalid ? InvalidKnowledge(invalid) : null;
    }

    private static bool Fits(string? value, int maximum) => value is null || value.Length <= maximum;
    private static ValidationError Invalid(string path) => FieldErrors.On(AssistantAgentErrors.Invalid, path);
    private static ValidationError InvalidKnowledge(string path) => FieldErrors.On(AssistantAgentErrors.InvalidKnowledge, path);
}

using System.Text.Json;
using System.Text.Json.Serialization;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal static class FormRuleProposalPolicy
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters =
        {
            new JsonStringEnumConverter<FormRuleEvent>(allowIntegerValues: false),
            new JsonStringEnumConverter<FormRuleActionKind>(allowIntegerValues: false),
            new JsonStringEnumConverter<FormEmailRecipientKind>(allowIntegerValues: false),
        },
    };

    internal static Result<FormRule> Read(StructuredRuleDraft proposal, IReadOnlyList<FormDraftQuestion> questions)
    {
        if (!HasText(proposal.Rule, "event") || !proposal.Rule.TryGetProperty("actions", out var actions)
            || actions.ValueKind != JsonValueKind.Array || actions.EnumerateArray().Any(action => !HasActionKind(action)))
            return FormRuleErrors.Invalid;
        FormRule? rule;
        try { rule = proposal.Rule.Deserialize<FormRule>(Json); }
        catch (JsonException) { return FormRuleErrors.Invalid; }
        if (rule is null) return FormRuleErrors.Invalid;
        var check = FormRulesPolicy.Check([rule], questions, unresolvedOrganizationTargets: true);
        if (check.IsFailure) return check.Error;
        var byField = questions.ToDictionary(question => question.FieldId);
        if (rule.Conditions.Any(condition => !KnownValues(condition, byField[condition.FieldId])))
            return FormRuleErrors.OptionUnavailable;
        return FormRulesPolicy.Normalize([rule with { Actions = rule.Actions.Select(ClearUnverifiedTargets).ToArray() }],
            unresolvedOrganizationTargets: true)[0];
    }

    private static bool HasActionKind(JsonElement action) => HasText(action, "kind")
        && (!action.TryGetProperty("emailRecipient", out var recipient) || recipient.ValueKind == JsonValueKind.Null
            || HasText(recipient, "kind"));

    private static bool HasText(JsonElement item, string name) => item.ValueKind == JsonValueKind.Object
        && item.TryGetProperty(name, out var text) && text.ValueKind == JsonValueKind.String;

    private static bool KnownValues(FormRuleCondition condition, FormDraftQuestion question) =>
        question.Type is not (FormQuestionType.Choice or FormQuestionType.MultiChoice) || condition.Values.Count == 0
        || (question.CatalogId is null && condition.Values.All(value => FormConditionOperators.TryParseId(value, out var choiceId)
            && question.Options.Any(option => option.ChoiceId == choiceId)));

    private static FormRuleAction ClearUnverifiedTargets(FormRuleAction action) => action with
    {
        RoleId = null,
        UserId = null,
        Template = null,
        EmailRecipient = action.EmailRecipient is { } email ? email with { RoleId = null, UserId = null, Address = null } : null,
    };
}

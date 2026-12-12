using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal static class FormTemplateRulePolicy
{
    public static Result Check(FormTemplateDraft draft, FormDraft form)
    {
        var questions = form.Questions.ToDictionary(question => question.FieldId);
        var options = draft.Catalogs.ToDictionary(catalog => catalog.CatalogRef,
            catalog => catalog.Items.Select(option => FormCatalogItem.NormalizeCode(option.Code)).ToHashSet(StringComparer.Ordinal));
        var rules = new List<FormRule>(draft.Rules.Count);
        for (var index = 0; index < draft.Rules.Count; index++)
        {
            var mapped = ReadRule(draft.Rules[index], index, questions, options);
            if (mapped.IsFailure) return mapped.Error;
            rules.Add(mapped.Value);
        }

        return FormRulesPolicy.Check(rules, form.Questions, unresolvedOrganizationTargets: true);
    }

    private static Result<FormRule> ReadRule(FormTemplateRule rule, int index, Dictionary<Guid, FormDraftQuestion> questions,
        Dictionary<Guid, HashSet<string>> options)
    {
        var conditions = new List<FormRuleCondition>(rule.Conditions.Count);
        for (var position = 0; position < rule.Conditions.Count; position++)
        {
            var condition = rule.Conditions[position];
            var invalid = FieldErrors.On(FormTemplateErrors.Invalid, $"rules[{index}].conditions[{position}]");
            if (condition is null || condition.Unavailable || condition.Values is null ||
                condition.Values.Count > FormRecordCondition.MaxValues || !questions.TryGetValue(condition.FieldId, out var question))
                return invalid;
            var read = ReadCondition(condition, question, options);
            if (read is null) return invalid;
            conditions.Add(read);
        }

        var actions = new List<FormRuleAction>(rule.Actions.Count);
        for (var position = 0; position < rule.Actions.Count; position++)
        {
            var action = rule.Actions[position];
            if (action is null || action.RoleHint?.Trim().Length > TextLimits.ShortName ||
                action.EmailRecipient is { Kind: not FormEmailRecipientKind.Answer, FieldId: not null })
                return FieldErrors.On(FormTemplateErrors.Invalid, $"rules[{index}].actions[{position}]");
            actions.Add(new FormRuleAction(action.Kind)
            {
                Text = action.Text,
                FieldId = action.FieldId,
                AttachPdf = action.AttachPdf,
                SubmitterMayDecide = action.SubmitterMayDecide,
                RejectReasonRequired = action.RejectReasonRequired,
                EmailRecipient = action.EmailRecipient is { } recipient
                    ? new FormRuleEmailRecipient(recipient.Kind, null, null, null, recipient.FieldId)
                    : null,
            });
        }

        return new FormRule(rule.Event, conditions, actions);
    }

    private static FormRuleCondition? ReadCondition(FormTemplateRuleCondition condition, FormDraftQuestion question,
        Dictionary<Guid, HashSet<string>> options)
    {
        if (question.CatalogId is { } catalogId && condition.Values.Count > 0)
        {
            if (condition.CatalogRef != catalogId || !options.TryGetValue(catalogId, out var codes) ||
                condition.Values.Any(value => string.IsNullOrWhiteSpace(value) || !codes.Contains(FormCatalogItem.NormalizeCode(value))))
                return null;
            // El validador de E21 recibe ids de opciones. En la plantilla la existencia ya quedó verificada por código.
            return new FormRuleCondition(condition.FieldId, condition.Operator, [.. condition.Values.Select(_ => Guid.NewGuid().ToString("D"))]);
        }
        if (condition.CatalogRef is not null && condition.CatalogRef != question.CatalogId) return null;
        if (question.CatalogId is null && question.Type is FormQuestionType.Choice or FormQuestionType.MultiChoice &&
            condition.Values.Any(value => !FormConditionOperators.TryParseId(value, out var id) || !question.Options.Any(option => option.ChoiceId == id)))
            return null;
        return new FormRuleCondition(condition.FieldId, condition.Operator, condition.Values);
    }
}

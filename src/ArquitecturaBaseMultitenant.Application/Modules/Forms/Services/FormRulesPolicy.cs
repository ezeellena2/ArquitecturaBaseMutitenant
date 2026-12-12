using System.Globalization;
using ArquitecturaBaseMultitenant.Application.Common.Text;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>Reglas de forma, orden, condiciones y datos de mensajes. La existencia de las referencias se comprueba bajo bloqueo.</summary>
internal static class FormRulesPolicy
{
    public static Result Check(IReadOnlyList<FormRule>? rules, IReadOnlyList<FormDraftQuestion> questions,
        bool unresolvedOrganizationTargets = false)
    {
        if (rules is null) return FieldErrors.On(FormRuleErrors.Invalid, "rules");
        if (rules.Count > FormRuleSet.MaxRules || rules.Any(rule => rule?.Actions?.Count > FormRuleSet.MaxSteps
            || rule?.Conditions?.Count > FormRuleSet.MaxSteps)) return FieldErrors.On(FormRuleErrors.TooMany, "rules");

        var byField = questions.ToDictionary(question => question.FieldId);
        var hasApproval = rules.SelectMany(rule => rule?.Actions ?? []).Any(action => action?.Kind == FormRuleActionKind.RequestApproval);
        var pdfEvent = hasApproval ? FormRuleEvent.Approved : FormRuleEvent.Received;
        for (var index = 0; index < rules.Count; index++)
        {
            var result = CheckRule(rules[index], index, byField, pdfEvent, unresolvedOrganizationTargets);
            if (result.IsFailure) return result;
        }
        return Result.Success();
    }

    public static bool RequiresRecordRead(IReadOnlyList<FormRule> rules) => rules.SelectMany(rule => rule.Actions).Any(action =>
        AttachesPdf(action) || action is { Kind: FormRuleActionKind.SendEmail, EmailRecipient.Kind: FormEmailRecipientKind.Answer }
        || MessageFields(action.Text).Any() || action.Template?.Variables.Any(variable => MessageFields(variable).Any()) == true);

    public static IReadOnlyList<FormRule> Normalize(IReadOnlyList<FormRule> rules, bool unresolvedOrganizationTargets = false) =>
        [.. rules.Select(rule => rule with
        {
            Actions = [.. rule.Actions.Select(action => NormalizeAction(action, unresolvedOrganizationTargets))],
        })];

    public static bool AttachesPdf(FormRuleAction action) => action.Kind == FormRuleActionKind.SendCustomerPdf
        || (RequiresMessage(action.Kind) && action.AttachPdf == true);

    private static Result CheckRule(FormRule? rule, int index, IReadOnlyDictionary<Guid, FormDraftQuestion> questions, FormRuleEvent pdfEvent,
        bool unresolvedOrganizationTargets)
    {
        var path = $"rules[{index}]";
        if (rule is null || !Enum.IsDefined(rule.Event) || rule.Conditions is null || rule.Actions is not { Count: > 0 })
            return FieldErrors.On(FormRuleErrors.Invalid, path);

        for (var conditionIndex = 0; conditionIndex < rule.Conditions.Count; conditionIndex++)
        {
            var condition = rule.Conditions[conditionIndex];
            if (!ValidCondition(condition, conditionIndex, questions))
                return FieldErrors.On(FormRuleErrors.Invalid, $"{path}.conditions[{conditionIndex}]");
        }

        var builtPdf = false;
        for (var actionIndex = 0; actionIndex < rule.Actions.Count; actionIndex++)
        {
            var action = rule.Actions[actionIndex];
            var actionPath = $"{path}.actions[{actionIndex}]";
            var isLast = actionIndex == rule.Actions.Count - 1;
            var result = CheckAction(action, actionPath, questions, rule.Event, pdfEvent, builtPdf, isLast, unresolvedOrganizationTargets);
            if (result.IsFailure) return result;
            builtPdf |= action.Kind == FormRuleActionKind.BuildPdf;
        }
        return Result.Success();
    }

    private static bool ValidCondition(FormRuleCondition? condition, int index, IReadOnlyDictionary<Guid, FormDraftQuestion> questions)
    {
        if (condition is null || condition.Values is null || !questions.TryGetValue(condition.FieldId, out var question)) return false;
        return (question.RowsOf is null || condition.Values.Count > 0) && condition.ToRecordCondition(index, question.Type).IsSuccess;
    }

    private static Result CheckAction(FormRuleAction? action, string path, IReadOnlyDictionary<Guid, FormDraftQuestion> questions,
        FormRuleEvent ruleEvent, FormRuleEvent pdfEvent, bool builtPdf, bool isLast, bool unresolvedOrganizationTargets)
    {
        if (action is null || !Enum.IsDefined(action.Kind) || !ValidTarget(action, questions, unresolvedOrganizationTargets))
            return FieldErrors.On(FormRuleErrors.Invalid, path);
        var attaches = AttachesPdf(action);
        if ((attaches || action.Kind == FormRuleActionKind.BuildPdf) && ruleEvent != pdfEvent || attaches && !builtPdf
            || action.Kind == FormRuleActionKind.RequestApproval && (!isLast || ruleEvent != FormRuleEvent.Received))
            return FieldErrors.On(FormRuleErrors.Invalid, path);

        return RequiresMessage(action.Kind) ? CheckMessage(action, path, questions, ruleEvent) : Result.Success();
    }

    private static Result CheckMessage(FormRuleAction action, string path, IReadOnlyDictionary<Guid, FormDraftQuestion> questions, FormRuleEvent ruleEvent)
    {
        if (TextNormalizer.Clean(action.Text) is not { } text || text.Length > TextLimits.LongText)
            return FieldErrors.On(FormRuleErrors.Invalid, path + ".text");
        if (!ValidPlaceholders(text, ruleEvent, questions, template: false)) return FieldErrors.On(FormRuleErrors.PlaceholderInvalid, path + ".text");

        if (UsesTemplate(action.Kind) && action.Template is { } template)
        {
            if (template.TemplateId == Guid.Empty || template.Variables is null
                || template.Variables.Any(value => value is null || value.Contains('\n') || value.Contains('\r') || value.Length > TextLimits.LongText))
                return FieldErrors.On(FormRuleErrors.Invalid, path + ".template");
            if (template.Variables.Any(value => !ValidPlaceholders(value, ruleEvent, questions, template: true)))
                return FieldErrors.On(FormRuleErrors.PlaceholderInvalid, path + ".template.variables");
        }
        return Result.Success();
    }

    private static bool ValidTarget(FormRuleAction action, IReadOnlyDictionary<Guid, FormDraftQuestion> questions,
        bool unresolvedOrganizationTargets) => action.Kind switch
        {
            FormRuleActionKind.RequestApproval or FormRuleActionKind.NotifyRole => unresolvedOrganizationTargets || Supplied(action.RoleId),
            FormRuleActionKind.NotifyMember => unresolvedOrganizationTargets || Supplied(action.UserId),
            FormRuleActionKind.SendCustomerPdf => action.FieldId is { } fieldId && questions.GetValueOrDefault(fieldId) is
            { CatalogId: not null, Type: FormQuestionType.Choice, RowsOf: null },
            FormRuleActionKind.SendEmail => ValidEmailTarget(action.EmailRecipient, questions, unresolvedOrganizationTargets),
            _ => true,
        };

    private static bool ValidEmailTarget(FormRuleEmailRecipient? recipient, IReadOnlyDictionary<Guid, FormDraftQuestion> questions,
        bool unresolvedOrganizationTargets) => recipient?.Kind switch
        {
            FormEmailRecipientKind.Submitter => true,
            FormEmailRecipientKind.Role => unresolvedOrganizationTargets || Supplied(recipient.RoleId),
            FormEmailRecipientKind.Member => unresolvedOrganizationTargets || Supplied(recipient.UserId),
            FormEmailRecipientKind.Address => unresolvedOrganizationTargets || Email.Create(recipient.Address).IsSuccess,
            FormEmailRecipientKind.Answer => recipient.FieldId is { } id && questions.GetValueOrDefault(id) is { RowsOf: null, Type: FormQuestionType.Email },
            _ => false,
        };

    private static bool ValidPlaceholders(string message, FormRuleEvent ruleEvent, IReadOnlyDictionary<Guid, FormDraftQuestion> questions,
        bool template) => FormRuleTextPolicy.Placeholder().Matches(message).All(match => match.Groups[1].Value switch
        {
            "number" => true,
            "reason" => ruleEvent == FormRuleEvent.Rejected,
            var key => Guid.TryParse(key, CultureInfo.InvariantCulture, out var id)
                && questions.GetValueOrDefault(id) is { RowsOf: null } question
                && question.Type is not (FormQuestionType.Photo or FormQuestionType.Document)
                && (!template || question.Type is not (FormQuestionType.Rows or FormQuestionType.Location)),
        });

    private static IEnumerable<Guid> MessageFields(string? text) => text is null ? [] : FormRuleTextPolicy.Placeholder().Matches(text)
        .Select(match => Guid.TryParse(match.Groups[1].Value, CultureInfo.InvariantCulture, out var id) ? (Guid?)id : null).OfType<Guid>();

    private static FormRuleAction NormalizeAction(FormRuleAction action, bool unresolvedOrganizationTargets) => new(action.Kind)
    {
        RoleId = action.Kind is FormRuleActionKind.RequestApproval or FormRuleActionKind.NotifyRole ? action.RoleId : null,
        UserId = action.Kind == FormRuleActionKind.NotifyMember ? action.UserId : null,
        FieldId = action.Kind == FormRuleActionKind.SendCustomerPdf ? action.FieldId : null,
        Text = RequiresMessage(action.Kind) ? TextNormalizer.Clean(action.Text) : null,
        Template = UsesTemplate(action.Kind) ? action.Template : null,
        EmailRecipient = action.Kind == FormRuleActionKind.SendEmail ? NormalizeEmailTarget(action.EmailRecipient!, unresolvedOrganizationTargets) : null,
        AttachPdf = AttachPdfFlag(action),
        SubmitterMayDecide = action.Kind == FormRuleActionKind.RequestApproval && action.SubmitterMayDecide == true ? true : null,
        RejectReasonRequired = action.Kind == FormRuleActionKind.RequestApproval && action.RejectReasonRequired == false ? false : null,
    };

    private static FormRuleEmailRecipient NormalizeEmailTarget(FormRuleEmailRecipient recipient, bool unresolvedOrganizationTargets) => new(recipient.Kind,
        recipient.Kind == FormEmailRecipientKind.Role ? recipient.RoleId : null,
        recipient.Kind == FormEmailRecipientKind.Member ? recipient.UserId : null,
        recipient.Kind == FormEmailRecipientKind.Address && !unresolvedOrganizationTargets ? Email.Create(recipient.Address).Value.Value : null,
        recipient.Kind == FormEmailRecipientKind.Answer ? recipient.FieldId : null);

    private static bool? AttachPdfFlag(FormRuleAction action) => action.Kind != FormRuleActionKind.SendCustomerPdf && AttachesPdf(action) ? true : null;
    private static bool Supplied(Guid? id) => id is { } value && value != Guid.Empty;
    private static bool RequiresMessage(FormRuleActionKind kind) => kind is not (FormRuleActionKind.BuildPdf or FormRuleActionKind.RequestApproval);
    private static bool UsesTemplate(FormRuleActionKind kind) => RequiresMessage(kind) && kind != FormRuleActionKind.SendEmail;
}

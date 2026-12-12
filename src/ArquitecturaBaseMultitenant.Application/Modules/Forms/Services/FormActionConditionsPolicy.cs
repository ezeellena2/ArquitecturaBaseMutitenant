using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>Prepara las mismas condiciones que la planilla para la versión con que se guardó la respuesta.</summary>
internal static class FormActionConditionsPolicy
{
    public static IReadOnlyList<FormRecordConditionFilter>? Prepare(FormSealedRule rule, FormVersion version) =>
        Prepare(rule.Conditions, version.Id, version.ReadQuestions());

    public static IReadOnlyList<FormRecordConditionFilter>? Prepare(IReadOnlyList<FormRuleCondition> conditions, Guid versionId,
        IReadOnlyList<FormDraftQuestion> versionQuestions)
    {
        var questions = versionQuestions.ToDictionary(question => question.FieldId);
        var filters = new List<FormRecordConditionFilter>(conditions.Count);
        for (var index = 0; index < conditions.Count; index++)
        {
            var condition = conditions[index];
            if (!questions.TryGetValue(condition.FieldId, out var question))
            {
                if (condition.Operator is not (FormConditionOperators.Unanswered or FormConditionOperators.NotAsked))
                    return null;
                continue;
            }

            var typed = condition.ToRecordCondition(index, question.Type);
            if (typed.IsFailure) return null;
            filters.Add(new FormRecordConditionFilter(typed.Value, new HashSet<Guid> { versionId }) { RowsOf = question.RowsOf });
        }

        return filters;
    }
}

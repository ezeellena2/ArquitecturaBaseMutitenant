using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormTemplateRuleSuggestionsBuilder(IFormTemplateSuggestionReader reader)
{
    internal async Task<FormRulesResponse> ApplyAsync(FormStoredDetailRow form, IReadOnlyList<FormDraftQuestion> questions,
        FormRulesResponse response, CancellationToken ct)
    {
        if (form.SourceTemplateId is not { } templateId || form.SourceTemplateVersion is not { } version
            || await reader.FindSnapshotAsync(templateId, version, ct) is not { } snapshot) return response;

        var template = FormTemplateDraft.Read(snapshot);
        if (template.Rules.Count == 0) return response;
        var originalTypes = template.Questions.ToDictionary(question => question.FieldId, question => question.Type);
        var byId = questions.ToDictionary(question => question.FieldId);
        var catalogs = FormDraft.FromJson(form.DraftJson).SourceTemplateCatalogs;
        var keys = template.Rules.SelectMany(rule => rule.Conditions)
            .Select(condition => (Condition: condition, CatalogId: OriginalCatalog(condition, byId.GetValueOrDefault(condition.FieldId), catalogs)))
            .Where(pair => pair.CatalogId.HasValue)
            .SelectMany(pair => pair.Condition.Values.Select(code => new FormSuggestionOptionKey(
                pair.CatalogId!.Value, FormCatalogItem.NormalizeCode(code))))
            .Distinct().ToArray();
        var options = (await reader.ListOptionsAsync(keys, ct))
            .ToDictionary(option => new FormSuggestionOptionKey(option.CatalogId, option.Code));

        var selected = new Dictionary<(Guid FieldId, Guid OptionId), FormRuleSelectedQuestionOptionResponse>();
        var suggestions = template.Rules.Select(rule => rule with
        {
            Conditions = [.. rule.Conditions.Select(condition =>
                Resolve(condition, byId.GetValueOrDefault(condition.FieldId), originalTypes, catalogs, options, selected))],
        }).ToArray();
        return response with
        {
            SuggestedRules = suggestions,
            SelectedOptions = response.SelectedOptions with { QuestionOptions = [.. selected.Values] },
        };
    }

    private static FormTemplateRuleCondition Resolve(FormTemplateRuleCondition condition, FormDraftQuestion? question,
        Dictionary<Guid, FormQuestionType> originalTypes, IReadOnlyDictionary<Guid, Guid>? catalogs,
        Dictionary<FormSuggestionOptionKey, FormSuggestedOptionRow> options,
        Dictionary<(Guid FieldId, Guid OptionId), FormRuleSelectedQuestionOptionResponse> selected)
    {
        if (question is null || !originalTypes.TryGetValue(condition.FieldId, out var type) || question.Type != type)
            return condition with { Unavailable = true };
        if (condition.CatalogRef is null)
        {
            var isChoice = question.Type is FormQuestionType.Choice or FormQuestionType.MultiChoice;
            return condition with
            {
                Unavailable = isChoice && condition.Values.Any(value =>
                !Guid.TryParse(value, out var id) || question.Options.All(choice => choice.ChoiceId != id))
            };
        }
        if (OriginalCatalog(condition, question, catalogs) is not { } catalogId) return condition with { Unavailable = true };

        var unavailable = false;
        var values = new List<string>(condition.Values.Count);
        foreach (var code in condition.Values)
        {
            if (!options.TryGetValue(new(catalogId, FormCatalogItem.NormalizeCode(code)), out var option))
            {
                unavailable = true;
                values.Add(code);
                continue;
            }

            unavailable |= !option.Available;
            values.Add(option.Id.ToString("D"));
            selected[(question.FieldId, option.Id)] = new(question.FieldId, option.Id, option.Label, option.Available);
        }
        return condition with { Values = values, Unavailable = unavailable };
    }

    /// <summary>
    /// Sin el mapa (un borrador que guardó la versión anterior durante un despliegue lo pierde, ADR 0060), la pregunta copiada,
    /// que conserva su <c>FieldId</c>, dice qué catálogo de la organización corresponde al de la plantilla.
    /// </summary>
    private static Guid? OriginalCatalog(FormTemplateRuleCondition condition, FormDraftQuestion? question,
        IReadOnlyDictionary<Guid, Guid>? catalogs) =>
        condition.CatalogRef is null || question?.CatalogId is not { } current ? null
        : catalogs is null ? current
        : catalogs.TryGetValue(condition.CatalogRef.Value, out var original) && current == original ? original : null;
}

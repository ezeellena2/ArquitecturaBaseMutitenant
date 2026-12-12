using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>Evalúa las condiciones contra la respuesta ya guardada y deja el sellado final al canal dueño.</summary>
internal sealed class FormSuggestionRuntimeBuilder(IFormSuggestionRepository suggestions, IFeatureService features)
{
    public async Task<IReadOnlyList<StructuredRecordSuggestion>> BuildAsync(FormStoredRecordSnapshotRow record, CancellationToken ct)
    {
        if (!record.SourceKey.StartsWith(FormRecord.WhatsAppChannel + ":", StringComparison.Ordinal)) return [];
        var active = FormSuggestionPolicy.Read(await suggestions.FindCurrentAsync(record.DefinitionId, ct));
        if (active.Count == 0) return [];
        var ids = active.Select(item => item.DestinationId).Append(record.DefinitionId).Distinct().ToArray();
        var routes = (await suggestions.ListDestinationsAsync(ids, ct)).ToDictionary(row => row.Id);
        if (routes.GetValueOrDefault(record.DefinitionId) is not { } source
            || FormSuggestionPolicy.DestinationState(source, source.Audience) != FormSuggestionDestinationState.Available) return [];

        var questions = FormDraft.QuestionsFromJson(record.QuestionsJson);
        var conditions = new Dictionary<Guid, IReadOnlyList<FormRecordConditionFilter>>();
        foreach (var item in active)
        {
            if (routes.GetValueOrDefault(item.DestinationId) is { } target
                && FormSuggestionPolicy.DestinationState(target, source.Audience) == FormSuggestionDestinationState.Available
                && FormActionConditionsPolicy.Prepare(item.Conditions, record.VersionId, questions) is { } filters)
                conditions[item.Id] = filters;
        }

        var matches = (await suggestions.ListMatchingAsync(record.RecordId, conditions, ct)).ToHashSet();
        if (matches.Count == 0) return [];
        var assistant = await features.IsEnabledAsync("assistant", ct);
        var sourceFields = questions.ToDictionary(question => question.FieldId);
        var values = record.Values.ToLookup(value => value.FieldId);
        return [.. active.Where(item => matches.Contains(item.Id)).Select(item => ToSuggestion(item, routes[item.DestinationId], sourceFields, values, assistant))];
    }

    private static StructuredRecordSuggestion ToSuggestion(FormSuggestion item, FormSuggestionFormRow target,
        Dictionary<Guid, FormDraftQuestion> sourceFields, ILookup<Guid, FormStoredRecordValueRow> values, bool assistant)
    {
        var targetFields = FormSuggestionPolicy.Questions(target);
        var proposed = new List<StructuredCapturedValue>();
        foreach (var mapping in item.Mappings)
        {
            if (!sourceFields.TryGetValue(mapping.FromFieldId, out var from) || !targetFields.TryGetValue(mapping.ToFieldId, out var to)
                || !FormSuggestionPolicy.CanMap(from, to) || values[from.FieldId].FirstOrDefault() is not { } answer) continue;

            var choice = answer.ChoiceId is { } choiceId && answer.ChoiceLabel is { } label
                ? new StructuredChosenOption(choiceId, label, answer.CatalogId) : null;
            if (to.Type == FormQuestionType.Choice && (choice is null || !CanPrefillChoice(to, choice))) continue;
            proposed.Add(new(to.FieldId, answer.TextValue, answer.NumberValue, answer.DateValue, answer.BoolValue, choice is null ? null : [choice]));
        }
        var mode = assistant && item.Mode == FormSuggestionMode.Assistant ? StructuredSuggestionMode.Assistant : StructuredSuggestionMode.Always;
        return new(target.Id, target.ActiveVersionId!.Value, mode, proposed)
        {
            SuggestionId = item.Id,
            Name = target.Name,
            VersionNumber = target.VersionNumber,
            PrefillLabels = proposed.ToDictionary(value => value.FieldId, value => targetFields[value.FieldId].Label),
        };
    }

    private static bool CanPrefillChoice(FormDraftQuestion field, StructuredChosenOption choice) => field.CatalogId is { } catalogId
        ? choice.CatalogId == catalogId
        : field.Options.Any(option => option.ChoiceId == choice.ChoiceId);
}

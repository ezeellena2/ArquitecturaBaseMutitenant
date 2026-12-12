using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal static class FormSuggestionPolicy
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static Result Check(FormSuggestionFormRow source, IReadOnlyList<FormSuggestion>? items,
        IReadOnlyList<FormSuggestionFormRow> targets, IReadOnlyList<FormSuggestion> previous)
    {
        if (source.AppOnly || items is not { Count: <= FormSuggestionLimits.PerForm }) return Invalid("suggestions");

        var ids = new HashSet<Guid>();
        var questions = Questions(source);
        for (var index = 0; index < items.Count; index++)
        {
            var suggestion = items[index];
            var path = $"suggestions[{index}]";
            if (suggestion is null || suggestion.Id == Guid.Empty || !ids.Add(suggestion.Id)) return Invalid(path + ".id");
            if (!Enum.IsDefined(suggestion.Mode)) return Invalid(path + ".mode");
            if (suggestion.DestinationId == source.Id) return Invalid(path + ".destinationId");

            var target = targets.FirstOrDefault(form => form.Id == suggestion.DestinationId);
            if (target is null || DestinationState(target, source.Audience) != FormSuggestionDestinationState.Available)
            {
                if (previous.FirstOrDefault(saved => saved.Id == suggestion.Id) is { } saved && Serialize([saved]) == Serialize([suggestion])) continue;
                return Invalid(path + ".destinationId");
            }

            var validation = CheckFields(suggestion, questions, Questions(target), path);
            if (validation.IsFailure) return validation;
        }

        return Result.Success();
    }

    public static FormSuggestionDestinationState DestinationState(FormSuggestionFormRow form, FormAudience source) =>
        !MatchesAudience(source, form.Audience) || form.ActiveVersionId is null ? FormSuggestionDestinationState.Unavailable
        : form.AppOnly ? FormSuggestionDestinationState.AppOnly
        : !FormAvailabilityPolicy.IsAvailable(form.ActiveVersionId, form.DeactivatedAtUtc) ? FormSuggestionDestinationState.Deactivated
        : FormSuggestionDestinationState.Available;

    public static bool MatchesAudience(FormAudience source, FormAudience destination) => destination == FormAudience.Both || source == destination;

    public static bool CanMap(FormDraftQuestion source, FormDraftQuestion destination) =>
        source.RowsOf is null && destination.RowsOf is null && destination.DependsOnFieldId is null && destination.VisibleIf is not { Count: > 0 }
        && source.Type == destination.Type && (source.Type is FormQuestionType.ShortText or FormQuestionType.LongText or FormQuestionType.Number
            or FormQuestionType.Date or FormQuestionType.YesNo || (source.Type == FormQuestionType.Choice && SameChoices(source, destination)));

    private static bool SameChoices(FormDraftQuestion source, FormDraftQuestion destination) =>
        source.CatalogId is { } catalog ? destination.CatalogId == catalog
        : destination.CatalogId is null && source.Options.Any(option => destination.Options.Any(current => current.ChoiceId == option.ChoiceId));

    public static IReadOnlyDictionary<Guid, FormDraftQuestion> Questions(FormSuggestionFormRow form) =>
        FormDraft.QuestionsFromJson(form.QuestionsJson).ToDictionary(question => question.FieldId);

    public static string Serialize(IReadOnlyList<FormSuggestion> suggestions) => JsonSerializer.Serialize(suggestions, Json);

    public static IReadOnlyList<FormSuggestion> Read(FormSuggestionSet? set) => set is null
        ? [] : JsonSerializer.Deserialize<FormSuggestion[]>(set.SuggestionsJson, Json) ?? [];

    public static FormSuggestionEditorSnapshot? ReadEditor(FormSuggestionSet? set) => set is null
        ? null : JsonSerializer.Deserialize<FormSuggestionEditorSnapshot>(set.EditorSnapshotJson, Json);

    public static string SerializeEditor(FormSuggestionEditorSnapshot editor) => JsonSerializer.Serialize(editor, Json);

    private static Result CheckFields(FormSuggestion item, IReadOnlyDictionary<Guid, FormDraftQuestion> questions,
        IReadOnlyDictionary<Guid, FormDraftQuestion> destination, string path)
    {
        if (item.Conditions is not { Count: <= FormSuggestionLimits.Conditions }) return Invalid(path + ".conditions");
        for (var index = 0; index < item.Conditions.Count; index++)
        {
            var condition = item.Conditions[index];
            if (condition?.Values is null || !questions.TryGetValue(condition.FieldId, out var question)
                || !condition.ToRecordCondition(index, question.Type).IsSuccess)
                return Invalid($"{path}.conditions[{index}]");
        }

        if (item.Mappings is not { Count: <= FormSuggestionLimits.Mappings }) return Invalid(path + ".mappings");
        var pickedTargets = new HashSet<Guid>();
        for (var index = 0; index < item.Mappings.Count; index++)
        {
            var mapping = item.Mappings[index];
            if (mapping is null || !questions.TryGetValue(mapping.FromFieldId, out var source)
                || !destination.TryGetValue(mapping.ToFieldId, out var target) || !pickedTargets.Add(target.FieldId) || !CanMap(source, target))
                return Invalid($"{path}.mappings[{index}]");
        }

        return Result.Success();
    }

    internal static ValidationError Invalid(string field) => FieldErrors.On(FormSuggestionErrors.Invalid, field);
}

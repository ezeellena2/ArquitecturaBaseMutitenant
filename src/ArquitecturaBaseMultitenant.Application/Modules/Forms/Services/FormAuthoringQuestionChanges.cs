using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>Compara vistas validadas y devuelve solo las identidades vigentes que se marcan en el borrador corregido.</summary>
internal static class FormAuthoringQuestionChanges
{
    public static IReadOnlyList<Guid> Find(JsonElement previous, JsonElement current, JsonElement draft)
    {
        if (FormAuthoringJson.Read<FormAuthoringFormContent>(previous) is not { Questions: { } oldQuestions }
            || FormAuthoringJson.Read<FormAuthoringFormContent>(current) is not { Questions: { } newQuestions }) return [];
        var oldById = oldQuestions.ToDictionary(question => question.FieldId, WithoutIds);
        var aliases = ReadAliases(newQuestions, FormAuthoringJson.Read<CreateFormRequest>(draft)?.Questions ?? []);
        var newIds = newQuestions.Select(question => aliases.Field(question.FieldId)).ToHashSet();
        // Si el modelo omitió las identidades de la propuesta anterior, una pregunta idéntica cuenta una sola vez.
        var unmatched = oldById.Where(question => !newIds.Contains(question.Key))
            .GroupBy(question => question.Value.GetRawText(), StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Count(), StringComparer.Ordinal);
        return [.. newQuestions.Where(question => Changed(aliases.Map(question), oldById, unmatched)).Select(question => question.FieldId)];
    }

    private static bool Changed(FormQuestionResponse question, Dictionary<Guid, JsonElement> oldById,
        Dictionary<string, int> unmatched)
    {
        var current = WithoutIds(question);
        if (oldById.TryGetValue(question.FieldId, out var old)) return !JsonElement.DeepEquals(old, current);
        var key = current.GetRawText();
        if (!unmatched.TryGetValue(key, out var count) || count == 0) return true;
        unmatched[key] = count - 1;
        return false;
    }

    private static JsonElement WithoutIds(FormQuestionResponse question) => FormAuthoringJson.Write(question with
    {
        FieldId = Guid.Empty,
        Options = [.. (question.Options ?? []).Select(option => option with { ChoiceId = Guid.Empty })],
    });

    private static DraftAliases ReadAliases(IReadOnlyList<FormQuestionResponse> questions, IReadOnlyList<FormQuestionInput> inputs)
    {
        var fields = new Dictionary<Guid, Guid>();
        var options = new Dictionary<(Guid Field, Guid Choice), Guid>();
        foreach (var (question, input) in questions.Zip(inputs))
        {
            if (input.ClientFieldId is { } field) fields.Add(question.FieldId, field);
            foreach (var (current, source) in question.Options.Zip(input.Options ?? []))
                if (source.ClientChoiceId is { } choice) options.Add((question.FieldId, current.ChoiceId), choice);
        }
        return new(fields, options);
    }

    private sealed record DraftAliases(Dictionary<Guid, Guid> Fields, Dictionary<(Guid Field, Guid Choice), Guid> Options)
    {
        public Guid Field(Guid id) => Fields.GetValueOrDefault(id, id);
        private Guid? Reference(Guid? id) => id is { } field ? Field(field) : null;

        public FormQuestionResponse Map(FormQuestionResponse question) => question with
        {
            FieldId = Field(question.FieldId),
            RowsOf = Reference(question.RowsOf),
            VisibleIf = question.VisibleIf?.Select(Condition).ToArray(),
            Calculation = question.Calculation is { Tokens: { } tokens } calculation
                ? calculation with { Tokens = [.. tokens.Select(token => token with { FieldId = Reference(token.FieldId) })] }
                : question.Calculation,
        };

        private FormLogicConditionInput Condition(FormLogicConditionInput condition) => condition with
        {
            FieldId = Reference(condition.FieldId),
            Values = condition.FieldId is { } field ? condition.Values?.Select(value => Choice(field, value)).ToArray() : condition.Values,
        };

        private string Choice(Guid field, string value) => FormConditionOperators.TryParseId(value, out var id)
            && Options.TryGetValue((field, id), out var alias) ? alias.ToString("D") : value;
    }
}

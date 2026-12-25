using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Text;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal static class FormEntryAnswerPolicy
{
    public static Result<StructuredRecordCapture> Parse(string? answers, Guid formId, Guid versionId, StructuredRecipient respondent,
        IReadOnlyList<FormDraftQuestion> questions)
    {
        if (versionId == Guid.Empty || string.IsNullOrWhiteSpace(answers)) return FormEntryErrors.AnswersInvalid;
        try
        {
            using var parsed = JsonDocument.Parse(answers, new JsonDocumentOptions { MaxDepth = 8 });
            return ParseRoot(parsed.RootElement, new StructuredRecordCapture(string.Empty, formId, versionId, respondent, default, []), questions);
        }
        catch (JsonException)
        {
            return FormEntryErrors.AnswersInvalid;
        }
    }

    private static Result<StructuredRecordCapture> ParseRoot(JsonElement root, StructuredRecordCapture capture,
        IReadOnlyList<FormDraftQuestion> questions)
    {
        if (root.ValueKind != JsonValueKind.Array || root.GetArrayLength() > FormDraft.MaxQuestions + 1)
            return FormEntryErrors.AnswersInvalid;
        var byId = questions.Where(question => question.RowsOf is null).ToDictionary(question => question.FieldId);
        var seen = new HashSet<Guid>();
        var invalid = new HashSet<Guid>();
        var values = new List<StructuredCapturedValue>();
        StructuredCapturedRows? rows = null;
        foreach (var answer in root.EnumerateArray())
        {
            if (!TryFieldId(answer, out var id) || !byId.TryGetValue(id, out var question) || !seen.Add(id))
                return FormEntryErrors.AnswersInvalid;
            if (question.Type == FormQuestionType.Rows)
            {
                var parsed = ParseRows(answer, id, questions);
                if (parsed.IsFailure) return parsed.Error;
                rows = parsed.Value;
            }
            else if (!TryValue(answer, question, out var value)) invalid.Add(id);
            else if (value is not null) values.Add(value);
        }
        return capture with { Values = values, Rows = rows, InvalidFieldIds = invalid };
    }

    private static Result<StructuredCapturedRows> ParseRows(JsonElement answer, Guid blockId,
        IReadOnlyList<FormDraftQuestion> questions)
    {
        var path = $"questions.{blockId:D}";
        if (answer.EnumerateObject().Count() != 2 || !answer.TryGetProperty("rows", out var rows)
            || rows.ValueKind != JsonValueKind.Array || rows.GetArrayLength() > FormDraftLogic.MaxRows)
            return FormEntryErrors.At(path, FormRecordErrors.RowsInvalid);

        var children = questions.Where(question => question.RowsOf == blockId).ToDictionary(question => question.FieldId);
        var items = new List<IReadOnlyList<StructuredCapturedValue>>();
        foreach (var row in rows.EnumerateArray())
        {
            var parsed = ParseRow(row, children, $"{path}.{items.Count}");
            if (parsed.IsFailure) return parsed.Error;
            items.Add(parsed.Value);
        }
        return new StructuredCapturedRows(blockId, items);
    }

    private static Result<IReadOnlyList<StructuredCapturedValue>> ParseRow(JsonElement row,
        Dictionary<Guid, FormDraftQuestion> children, string path)
    {
        if (row.ValueKind != JsonValueKind.Array || row.GetArrayLength() > children.Count)
            return FormEntryErrors.At(path, FormRecordErrors.RowsInvalid);
        var seen = new HashSet<Guid>();
        var values = new List<StructuredCapturedValue>();
        foreach (var answer in row.EnumerateArray())
        {
            if (!TryFieldId(answer, out var id) || !children.TryGetValue(id, out var question) || !seen.Add(id))
                return FormEntryErrors.At(path, FormRecordErrors.RowsInvalid);
            if (!TryValue(answer, question, out var value))
                return FormEntryErrors.At($"{path}.{id:D}",
                    question.Type == FormQuestionType.Number ? FormRecordErrors.NumberInvalid : FormRecordErrors.InvalidResponse);
            if (value is not null) values.Add(value);
        }
        return values;
    }

    private static bool TryValue(JsonElement answer, FormDraftQuestion question, out StructuredCapturedValue? captured)
    {
        captured = null;
        if (question.Type is FormQuestionType.Calculation or FormQuestionType.Photo or FormQuestionType.Document
            || answer.EnumerateObject().Count() != 2 || !answer.TryGetProperty("value", out var value)) return false;
        if (value.ValueKind == JsonValueKind.Null) return true;
        var id = question.FieldId;
        captured = question.Type switch
        {
            FormQuestionType.ShortText or FormQuestionType.LongText when value.ValueKind == JsonValueKind.String =>
                new(id, Text: TextNormalizer.Clean(value.GetString())),
            FormQuestionType.Email when value.ValueKind == JsonValueKind.String && string.IsNullOrWhiteSpace(value.GetString()) => new(id),
            FormQuestionType.Email when value.ValueKind == JsonValueKind.String && Email.Create(value.GetString()) is { IsSuccess: true } email =>
                new StructuredCapturedValue(id) { Email = email.Value },
            FormQuestionType.Number when value.ValueKind == JsonValueKind.String && value.GetString() is { Length: <= 64 } number
                && FormCatalogValueText.TryParseNumber(number, wholeNumber: false, out var parsed) => new(id, Number: parsed),
            FormQuestionType.Date when value.ValueKind == JsonValueKind.String
                && FormCatalogValueText.TryParseDate(value.GetString()!, out var day) => new(id, Date: day),
            FormQuestionType.YesNo when value.ValueKind is JsonValueKind.True or JsonValueKind.False => new(id, Bool: value.GetBoolean()),
            FormQuestionType.Location when StructuredRecordLocation.Read(value) is { } point => new(id, Location: point),
            FormQuestionType.Choice when TryId(value, out var selected) => new(id, Choices: [new(selected, string.Empty, question.CatalogId)]),
            FormQuestionType.MultiChoice when ReadChoices(value, question.CatalogId) is { } choices => new(id, Choices: choices),
            _ => null,
        };
        return captured is not null;
    }

    private static List<StructuredChosenOption>? ReadChoices(JsonElement value, Guid? catalogId)
    {
        if (value.ValueKind != JsonValueKind.Array || value.GetArrayLength() > FormDraft.MaxMultiChoiceOptions) return null;
        var choices = new List<StructuredChosenOption>();
        foreach (var option in value.EnumerateArray())
        {
            if (!TryId(option, out var id)) return null;
            choices.Add(new StructuredChosenOption(id, string.Empty, catalogId));
        }
        return choices;
    }

    private static bool TryFieldId(JsonElement answer, out Guid id)
    {
        id = default;
        return answer.ValueKind == JsonValueKind.Object && answer.TryGetProperty("fieldId", out var fieldId) && TryId(fieldId, out id);
    }

    private static bool TryId(JsonElement value, out Guid id)
    {
        id = default;
        return value.ValueKind == JsonValueKind.String && value.TryGetGuid(out id) && id != Guid.Empty;
    }
}

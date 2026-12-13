using System.Text.Json;
using System.Text.Json.Serialization;
using ArquitecturaBaseMultitenant.Application.Common.Conversations;
using ArquitecturaBaseMultitenant.Application.Common.Text;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

internal static class AssistantDocumentResultPolicy
{
    private const int MaxResponseCharacters = 64 * 1024;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        MaxDepth = 8,
        PropertyNameCaseInsensitive = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    public static StructuredDocumentClassification? Classification(string? response, StructuredDocumentInput input)
    {
        if (Read<ClassificationOutput>(response) is not { DefinitionIds: { Length: <= 2 } ids, ReadText: { } text } parsed) return null;
        var candidates = input.Candidates.Select(candidate => candidate.DefinitionId).ToHashSet();
        if (ids.Any(id => !candidates.Contains(id)) || ids.Distinct().Count() != ids.Length) return null;
        var read = TextNormalizer.Clean(text);
        if (read is null) return ids.Length == 0 && input.Content is StructuredDocumentBinary { MediaType: FileMediaTypes.Jpeg or FileMediaTypes.Png }
            ? new([], string.Empty, null) : null;
        return new(ids, read, TextNormalizer.Truncate(TextNormalizer.Clean(parsed.Topic), TextLimits.Description))
        {
            SearchValues = [.. (parsed.SearchValues ?? []).Take(20).Select(MapSearchValue).OfType<StructuredDocumentSearchValue>()],
        };
    }

    public static StructuredDocumentExtraction? Extraction(string? response, StructuredDocumentInput input)
    {
        if (input.Candidates is not [var candidate] || Read<ExtractionOutput>(response) is not { Values: { } fields } output
            || fields.Length > candidate.Questions.Count) return null;
        var allowed = candidate.Questions.ToDictionary(question => question.FieldId, question => question.Type);
        var seen = new HashSet<Guid>();
        var values = new List<StructuredDocumentProposedValue>();
        foreach (var field in fields)
        {
            if (field is null || !allowed.TryGetValue(field.FieldId, out var type) || !seen.Add(field.FieldId)) return null;
            var bank = TextNormalizer.Truncate(TextNormalizer.Clean(field.BankName), TextLimits.Description);
            var value = MapValue(field, type);
            if (value is not null) values.Add(new(value, bank));
            else if (bank is not null && type is StructuredQuestionType.ShortText or StructuredQuestionType.LongText or StructuredQuestionType.Choice)
                values.Add(new(new StructuredCapturedValue(field.FieldId), bank));
        }
        var explanation = output.Explanation is { ValueKind: JsonValueKind.String } candidateExplanation
            ? DocumentExplanationPolicy.FromExtraction(candidateExplanation.GetString(), values) : null;
        return new(values) { Explanation = explanation };
    }

    public static StructuredDocumentSheetMap? SheetMapping(string? response, StructuredDocumentInput input)
    {
        if (input.Content is not StructuredDocumentTable sheet || Read<SheetOutput>(response) is not { Columns: { } columns } mapped)
            return null;
        if (mapped.DefinitionId is null) return columns.Length == 0 ? new(null, []) : null;
        if (input.Candidates.SingleOrDefault(candidate => candidate.DefinitionId == mapped.DefinitionId) is not { } selected ||
            columns.Length == 0 || columns.Length > selected.Questions.Count) return null;
        var fields = selected.Questions.Select(question => question.FieldId).ToHashSet();
        var seen = new HashSet<Guid>();
        var result = new List<StructuredDocumentColumn>(columns.Length);
        foreach (var column in columns)
        {
            if (column is null || column.ColumnIndex < 0 || column.ColumnIndex >= sheet.Headers.Count ||
                !fields.Contains(column.FieldId) || !seen.Add(column.FieldId)) return null;
            result.Add(column);
        }
        return new(selected.DefinitionId, result);
    }

    private static StructuredCapturedValue? MapValue(ProposedField field, StructuredQuestionType type)
    {
        var text = TextNormalizer.Clean(field.Text);
        var supplied = (text is null ? 0 : 1) + (field.Number is null ? 0 : 1) + (field.Date is null ? 0 : 1) + (field.Boolean is null ? 0 : 1);
        if (supplied > 1) return null;
        return type switch
        {
            StructuredQuestionType.Number when field.Number is { } number => new(field.FieldId, Number: number),
            StructuredQuestionType.Date when field.Date is { } date => new(field.FieldId, Date: date),
            StructuredQuestionType.YesNo when field.Boolean is { } boolean => new(field.FieldId, Bool: boolean),
            StructuredQuestionType.ShortText or StructuredQuestionType.LongText or StructuredQuestionType.Choice or StructuredQuestionType.Email
                when text is not null => new(field.FieldId, Text: text),
            _ => null,
        };
    }

    private static StructuredDocumentSearchValue? MapSearchValue(SearchValueOutput? value) => value switch
    {
        { Kind: "amount", Value: { Length: > 0 and <= 48 } text } => new(StructuredDocumentSearchKind.Amount, text),
        { Kind: "taxId", Value: { Length: > 0 and <= 48 } text } => new(StructuredDocumentSearchKind.TaxId, text),
        { Kind: "operation", Value: { Length: > 0 and <= 48 } text } => new(StructuredDocumentSearchKind.Operation, text),
        _ => null,
    };

    private static T? Read<T>(string? response) where T : class
    {
        if (string.IsNullOrWhiteSpace(response) || response.Length > MaxResponseCharacters) return null;
        try { return JsonSerializer.Deserialize<T>(response, Json); }
        catch (JsonException) { return null; }
    }

    private sealed record ClassificationOutput(Guid[]? DefinitionIds, string? ReadText, string? Topic, SearchValueOutput?[]? SearchValues);
    private sealed record SearchValueOutput(string? Kind, string? Value);
    private sealed record ExtractionOutput(ProposedField?[]? Values, JsonElement? Explanation);
    private sealed record ProposedField(Guid FieldId, string? Text, decimal? Number, DateOnly? Date, bool? Boolean, string? BankName);
    private sealed record SheetOutput(Guid? DefinitionId, StructuredDocumentColumn?[]? Columns);
}

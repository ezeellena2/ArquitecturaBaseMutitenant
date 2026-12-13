using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal static class FormDocumentRecordValuePolicy
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    internal static Result<StructuredRecordCapture> Parse(FormDocument document, FormVersion version, StructuredRecipient sender, string? answers)
    {
        if (!string.IsNullOrWhiteSpace(answers))
            return FormEntryAnswerPolicy.Parse(answers, version.DefinitionId, version.Id, sender, version.ReadQuestions());
        var emails = version.ReadQuestions().Where(question => question.Type == FormQuestionType.Email)
            .Select(question => question.FieldId).ToHashSet();
        var values = new List<StructuredCapturedValue>();
        foreach (var row in Read(document.ReviewedValues ?? document.Proposed))
        {
            if (row is not { Status: FormFixedValidationStatus.Valid, Value: { } value }) continue;
            if (emails.Contains(row.FieldId))
            {
                var email = Email.Create(value.Text);
                if (email.IsFailure) return FormEntryErrors.At($"questions.{row.FieldId:D}", email.Error);
                value = value with { Text = null, Email = email.Value };
            }
            values.Add(value);
        }
        return new StructuredRecordCapture(string.Empty, version.DefinitionId, version.Id, sender, default, values);
    }

    internal static IEnumerable<(StructuredCapturedValue? Proposed, StructuredCapturedValue? Confirmed)> Corrections(
        FormDocument document, FormReading reading, FormStoredRecordSnapshotRow record)
    {
        var hidden = record.HiddenFieldIds.ToHashSet();
        var proposed = Read(document.Proposed).ToDictionary(row => row.FieldId, row => row.Value);
        var confirmed = record.Values.ToLookup(value => value.FieldId);
        return reading.Fields.Where(field => !hidden.Contains(field.FieldId))
            .Select(field => (proposed.GetValueOrDefault(field.FieldId), ToCapture(confirmed[field.FieldId])));
    }

    internal static FormDocumentCheckedValue[] Read(string? payload) =>
        payload is null ? [] : JsonSerializer.Deserialize<FormDocumentCheckedValue[]>(payload, Json) ?? [];

    private static StructuredCapturedValue? ToCapture(IEnumerable<FormStoredRecordValueRow> values)
    {
        var rows = values.ToArray();
        if (rows.FirstOrDefault() is not { } first) return null;
        var choices = rows.Where(row => row.ChoiceId.HasValue).Select(row =>
            new StructuredChosenOption(row.ChoiceId!.Value, row.ChoiceLabel ?? string.Empty, row.CatalogId, row.ChoiceCode, row.ChoiceDetail, row.ChoiceValue))
            .ToArray();
        return new StructuredCapturedValue(first.FieldId, first.Type == FormQuestionType.Email ? null : first.TextValue,
            first.NumberValue, first.DateValue, first.BoolValue, choices.Length == 0 ? null : choices)
        {
            Email = first.Type == FormQuestionType.Email && Email.Create(first.TextValue) is { IsSuccess: true } email ? email.Value : null,
        };
    }
}

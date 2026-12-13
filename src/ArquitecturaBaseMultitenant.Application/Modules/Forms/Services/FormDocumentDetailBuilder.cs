using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormDocumentDetailBuilder(FormEntryOptionsResolver options)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    internal async Task<FormDocumentDetailResponse> BuildAsync(FormDocumentDetailRow row, FormDocumentRowResponse response,
        CancellationToken ct)
    {
        var proposed = ReadValues(row.Proposed);
        var values = row.Row.ReviewedValues is { } reviewed ? ReadValues(reviewed) : proposed;
        var reading = row.Version?.ReadReading();
        IReadOnlyList<FormDraftQuestion> questions = row.Version?.ReadQuestions() ?? [];
        var attachment = reading?.AttachmentFieldId;
        var fields = BuildFields(questions, proposed, values);
        var needsEntry = questions.Any(question => question.Required && question.Type != FormQuestionType.Calculation
            && (question.FieldId != attachment || question.MinFiles > 1)
            && !values.Any(value => value.FieldId == question.FieldId && value.Status == FormFixedValidationStatus.Valid));
        var entry = response.CanReview && response.State is FormDocumentState.Proposed or FormDocumentState.Unclassified
            ? await EntryAsync(row, ct) : null;
        return new(response, row.DefinitionId, row.Version?.Id, null, fields, row.DuplicateOf,
            row.Candidates, entry, response.State == FormDocumentState.Received, needsEntry,
            attachment, attachment is null ? null : row.ByteLength);
    }

    internal static string? Summary(string? json)
    {
        var parts = ReadValues(json).Where(value => value.Status == FormFixedValidationStatus.Valid)
            .Select(value => value.Value?.Choices is { Count: > 0 } choices ? choices[0].Label : value.Value?.Text)
            .Where(text => !string.IsNullOrWhiteSpace(text)).Distinct(StringComparer.Ordinal).Take(2).ToArray();
        return parts.Length == 0 ? null : string.Join(" · ", parts);
    }

    private static FormDocumentCheckedValue[] ReadValues(string? json) => json is null
        ? [] : JsonSerializer.Deserialize<FormDocumentCheckedValue[]>(json, Json) ?? [];

    private async Task<FormEntryResponse?> EntryAsync(FormDocumentDetailRow row, CancellationToken ct)
    {
        if (row.Version is not { } version || row.Row.SenderId is not { } senderId || row.Row.RecordPrefix is not { } prefix)
            return null;
        var sender = row.Row.SenderKind == FormRespondentKind.Member ? StructuredRecipient.Member(senderId) : StructuredRecipient.Contact(senderId);
        var sealedVersion = new FormStoredPublishedVersionRow(version.DefinitionId, version.Id, version.Number,
            prefix, version.Name, version.Audience, version.SubmitLabel, version.QuestionsJson, version.TitlesJson,
            version.ContentHash, version.MaxFileBytes, version.AppOnly, version.PublishedWithoutNumber);
        return await options.DescribeAsync(sealedVersion, sender, ct);
    }

    private static FormDocumentFieldResponse[] BuildFields(IReadOnlyList<FormDraftQuestion> questions,
        FormDocumentCheckedValue[] proposed, FormDocumentCheckedValue[] values)
    {
        var byId = values.ToDictionary(value => value.FieldId);
        var initial = proposed.ToDictionary(value => value.FieldId);
        return questions.Where(question => byId.ContainsKey(question.FieldId)).Select(question =>
        {
            var value = byId[question.FieldId];
            var state = value.Status switch
            {
                FormFixedValidationStatus.Valid => FormDocumentFieldState.Read,
                FormFixedValidationStatus.Review => FormDocumentFieldState.Review,
                _ => FormDocumentFieldState.Unread,
            };
            var original = initial.GetValueOrDefault(question.FieldId);
            return new FormDocumentFieldResponse(question.FieldId, question.Label, state,
                FormDocumentValueResponseBuilder.FromCapture(original?.Value), FormDocumentValueResponseBuilder.FromCapture(value.Value), []);
        }).ToArray();
    }
}

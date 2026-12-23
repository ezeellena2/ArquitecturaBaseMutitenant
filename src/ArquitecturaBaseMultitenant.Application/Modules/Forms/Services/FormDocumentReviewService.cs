using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Common;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormDocumentReviewService(IFormDocumentRepository documents, IFormRecordRepository records,
    IStructuredInboxAccess access, FormSettingsResolver settings, FormDocumentNoticeIssuer liveNotices, IUnitOfWork transactions, TimeProvider clock,
    ILogger<FormDocumentReviewService> logger) : IFormDocumentReviewService
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public Task<Result<VersionResponse>> SaveAsync(Guid id, uint version, IReadOnlyDictionary<Guid, JsonElement>? values, CancellationToken ct) =>
        OperationLog.RunAsync<VersionResponse>(logger, clock, "ReviewFormDocument", async () =>
        {
            if (values is null || values.Count == 0 || values.Count > FormDraft.MaxQuestions) return FormEntryErrors.AnswersInvalid;
            var saved = await transactions.ExecuteInTransactionAsync<Result<FormDocument>>(async token =>
            {
                if (await documents.GetForUpdateAsync(id, token) is not { } document) return FormDocumentErrors.NotFound;
                var inbox = document.Inbox == FormDocumentInbox.Internal ? StructuredConversationInbox.Internal : StructuredConversationInbox.Customers;
                if (!await access.CanAttendAsync(inbox, token)) return FormDocumentErrors.InboxForbidden;
                if (document.Version != version) return RequestErrors.ConcurrencyConflict;
                var limits = await settings.EffectiveDocumentLimitsAsync(token);
                var nowUtc = clock.GetUtcNow().UtcDateTime;
                var expiryShift = limits.ProposedExpiryDays - FormDocumentLimits.Defaults.ProposedExpiryDays;
                if (document.State != FormDocumentState.Proposed || document.ExpiresAtUtc is not { } expires
                    || expires.AddDays(expiryShift) <= nowUtc)
                    return FormDocumentErrors.AlreadyResolved;
                return await SaveLockedAsync(document, values, nowUtc, token);
            }, CommitPolicy.OnSuccess, ct);
            return VersionResponse.Of(saved);
        });

    private async Task<Result<FormDocument>> SaveLockedAsync(FormDocument document, IReadOnlyDictionary<Guid, JsonElement> values,
        DateTime nowUtc, CancellationToken ct)
    {
        if (document.VersionId is not { } id || await records.GetVersionAsync(id, ct) is not { } published
            || published.ReadReading() is not { } reading || Sender(document) is not { } sender)
            return FormDocumentErrors.NotFound;

        var result = Prepare(published, reading, sender, document.ReviewedValues ?? document.Proposed, values);
        if (result.IsFailure) return result.Error;
        var saved = document.UpdateReviewedValues(result.Value, nowUtc);
        if (saved.IsFailure) return saved.Error;
        liveNotices.Add();
        return document;
    }

    private static Result<string> Prepare(FormVersion version, FormReading reading, StructuredRecipient sender, string? previous,
        IReadOnlyDictionary<Guid, JsonElement> values)
    {
        FormDocumentCheckedValue[] prior = previous is null ? [] : JsonSerializer.Deserialize<FormDocumentCheckedValue[]>(previous, Json) ?? [];
        var byId = prior.ToDictionary(item => item.FieldId);
        var fields = reading.Fields.ToDictionary(field => field.FieldId);
        if (values.Keys.Any(id => !fields.ContainsKey(id))) return FormEntryErrors.AnswersInvalid;
        var payload = JsonSerializer.Serialize(values.Select(entry => new { fieldId = entry.Key, value = entry.Value }), Json);
        var answers = FormEntryAnswerPolicy.Parse(payload, version.DefinitionId, version.Id, sender, version.ReadQuestions());
        if (answers.IsFailure) return answers.Error;
        if (answers.Value.InvalidFieldIds.Count != 0) return FormEntryErrors.AnswersInvalid;

        var parsed = answers.Value.Values.ToDictionary(value => value.FieldId);
        foreach (var fieldId in values.Keys)
        {
            if (!parsed.TryGetValue(fieldId, out var value))
            {
                byId[fieldId] = new(fieldId, FormFixedValidationStatus.Unread, null);
                continue;
            }
            var checkedValue = value.Choices is { Count: 1 }
                ? new FormDocumentCheckedValue(fieldId, FormFixedValidationStatus.Valid, value)
                : FormDocumentValuePolicy.CheckValue(fields[fieldId], value);
            if (checkedValue.Status != FormFixedValidationStatus.Valid)
                return FormEntryErrors.At($"questions.{fieldId:D}", FormRecordErrors.InvalidResponse);
            byId[fieldId] = value.Email is { } email
                ? checkedValue with { Value = value with { Text = email.Value, Email = null } }
                : checkedValue;
        }

        return JsonSerializer.Serialize(reading.Fields.Where(field => byId.ContainsKey(field.FieldId))
            .Select(field => byId[field.FieldId]), Json);
    }

    private static StructuredRecipient? Sender(FormDocument document) => (document.SenderUserId, document.SenderContactId) switch
    {
        ({ } user, null) => StructuredRecipient.Member(user),
        (null, { } contact) => StructuredRecipient.Contact(contact),
        _ => null,
    };
}

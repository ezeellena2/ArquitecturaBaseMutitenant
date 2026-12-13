using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>Se conservan los valores válidos y los que la persona puede corregir. Un valor sin forma no se prellena.</summary>
internal sealed class FormDocumentValuePolicy(FormBankEntityResolver banks)
{
    internal async Task<IReadOnlyList<FormBankEntityRow>?> LoadBankSnapshotAsync(FormReading reading, CancellationToken ct) =>
        reading.Fields.Any(field => field.Validations.Contains(FormFixedValidation.BankFromAccount)) ? await banks.LoadAsync(ct) : null;

    internal Task<IReadOnlyList<FormDocumentCheckedValue>> CheckAsync(FormDocumentCandidate candidate, StructuredDocumentExtraction extraction, CancellationToken ct) =>
        CheckAsync(candidate, extraction, null, ct);

    internal async Task<IReadOnlyList<FormDocumentCheckedValue>> CheckAsync(FormDocumentCandidate candidate, StructuredDocumentExtraction extraction,
        IReadOnlyList<FormBankEntityRow>? snapshot, CancellationToken ct)
    {
        var reading = candidate.Reading;
        var supplied = extraction.Values.ToDictionary(item => item.Value.FieldId);
        var account = FindVerifiedAccount(reading, supplied);
        var results = new List<FormDocumentCheckedValue>(reading.Fields.Count);
        var choices = candidate.Model.Questions.Where(question => question.Type == StructuredQuestionType.Choice).Select(question => question.FieldId).ToHashSet();
        var emails = candidate.Model.Questions.Where(question => question.Type == StructuredQuestionType.Email).Select(question => question.FieldId).ToHashSet();
        foreach (var field in reading.Fields)
        {
            if (StructuredChatPrefillData.IsChatData(field.Data) || !supplied.TryGetValue(field.FieldId, out var item))
            {
                results.Add(new(field.FieldId, FormFixedValidationStatus.Unread, null));
                continue;
            }
            var checkedValue = field.Validations.Contains(FormFixedValidation.BankFromAccount)
                ? await CheckBankAsync(item, account, snapshot, ct) : CheckValue(field, item.Value);
            results.Add(emails.Contains(field.FieldId)
                ? CheckEmail(field.FieldId, item.Value) : EnsureAnOptionWasResolved(checkedValue, choices));
        }
        return results;
    }

    private static FormDocumentCheckedValue CheckEmail(Guid fieldId, StructuredCapturedValue value)
    {
        var email = Email.Create(value.Email?.Value ?? value.Text);
        return email.IsSuccess
            ? new(fieldId, FormFixedValidationStatus.Valid, value with { Text = email.Value.Value, Email = null })
            : new(fieldId, FormFixedValidationStatus.Unread, null);
    }

    private static FormDocumentCheckedValue EnsureAnOptionWasResolved(FormDocumentCheckedValue value, HashSet<Guid> choices) =>
        choices.Contains(value.FieldId) && value is { Status: FormFixedValidationStatus.Valid, Value.Choices: not { Count: 1 } }
            ? value with { Status = FormFixedValidationStatus.Review } : value;

    internal static FormDocumentCheckedValue CheckValue(FormReadingField field, StructuredCapturedValue value)
    {
        var text = Canonical(value);
        if (text is null) return new(field.FieldId, FormFixedValidationStatus.Unread, null);
        var statuses = field.Validations.Select(validation => FormFixedValidationPolicy.Evaluate(validation, text)).ToArray();
        if (statuses.Contains(FormFixedValidationStatus.Unread)) return new(field.FieldId, FormFixedValidationStatus.Unread, null);
        var status = statuses.Contains(FormFixedValidationStatus.Review) ? FormFixedValidationStatus.Review : FormFixedValidationStatus.Valid;
        return new(field.FieldId, status, value);
    }

    private async Task<FormDocumentCheckedValue> CheckBankAsync(StructuredDocumentProposedValue item, string? account,
        IReadOnlyList<FormBankEntityRow>? snapshot, CancellationToken ct)
    {
        var name = item.BankName ?? item.Value.Text;
        var (status, entity) = await banks.ResolveAsync(account, name, snapshot, ct);
        var value = entity?.Name ?? name;
        return new(item.Value.FieldId, status, status == FormFixedValidationStatus.Unread || value is null
            ? null : new StructuredCapturedValue(item.Value.FieldId, Text: value));
    }

    private static string? FindVerifiedAccount(FormReading reading, Dictionary<Guid, StructuredDocumentProposedValue> supplied)
    {
        var accounts = reading.Fields.Where(field => field.Validations.Contains(FormFixedValidation.CbuCvu))
            .Select(field => supplied.TryGetValue(field.FieldId, out var item) ? item.Value.Text : null)
            .Where(value => FormFixedValidationPolicy.BankCode(value) is not null).Distinct(StringComparer.Ordinal).Take(2).ToArray();
        return accounts.Length == 1 ? accounts[0] : null;
    }

    internal static string? Canonical(StructuredCapturedValue value) => value.Text?.Trim() switch
    {
        { Length: > 0 } text => text,
        _ when value.Number is { } number => FormCatalogValueText.Number(number),
        _ when value.Date is { } date => FormCatalogValueText.Date(date),
        _ when value.Bool is { } flag => flag ? "true" : "false",
        _ when value.Choices is { Count: 1 } choices => choices[0].Label,
        _ when value.Email is { } email => email.Value,
        _ => null,
    };
}

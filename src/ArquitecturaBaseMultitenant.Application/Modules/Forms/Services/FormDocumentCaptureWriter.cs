using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed record FormDocumentCaptureSource(FormDocument Document, FormDocumentCaptureFileRow? Attachment,
    string? Signature = null, int? ProposedExpiryDays = null)
{
    public override string ToString() => nameof(FormDocumentCaptureSource);
}

/// <summary>El documento y su original se comprueban en la UoW de numeración del Flow.</summary>
internal sealed class FormDocumentCaptureWriter(IFormDocumentRepository documents, IFormDocumentRecordReader records, IFormDocumentCaptureFileReader files,
    FormDocumentConfirmationPolicy confirmation, FormBankEntityResolver banks, FormSettingsResolver settings)
{
    internal async Task<Result<FormDocumentCaptureSource?>> ReadAsync(StructuredRecordCapture capture, FormVersion version,
        DateTime nowUtc, CancellationToken ct)
    {
        if (capture.SourceDocumentId is not { } documentId) return Result.Success<FormDocumentCaptureSource?>(null);
        var first = await documents.FindSnapshotAsync(documentId, ct);
        if (first is null || version.ReadReading() is not { } reading
            || !FormDocumentCapturePolicy.MatchesSource(first, capture, version.DefinitionId, reading.AttachmentFieldId))
            return FormDocumentErrors.NotFound;
        var signature = confirmation.Sign(version, reading, capture, FormRecord.WhatsAppChannel);
        if (signature.IsFailure) return signature.Error;
        var document = await confirmation.LockAsync(first, signature.Value, ct);
        if (document is null
            || !FormDocumentCapturePolicy.MatchesSource(document, capture, version.DefinitionId, reading.AttachmentFieldId))
            return FormDocumentErrors.NotFound;
        var limits = await settings.EffectiveDocumentLimitsAsync(ct);
        if (!FormDocumentCapturePolicy.CanConfirm(document, nowUtc, limits.ProposedExpiryDays) || document.Version != first.Version
            || document.Sha256 != first.Sha256 || await records.FindDuplicateAsync(document, signature.Value, ct) is not null)
            return FormRecordErrors.ReplayConflict;
        if (capture.SourceAttachmentFieldId is not { } field)
            return Result.Success<FormDocumentCaptureSource?>(new(document, null, signature.Value, limits.ProposedExpiryDays));
        var attachment = await files.FindAsync(documentId, document.FileId, field, ct);
        return attachment is null ? FormDocumentErrors.NotFound : Result.Success<FormDocumentCaptureSource?>(new(document, attachment, signature.Value, limits.ProposedExpiryDays));
    }

    internal async Task<Result> ValidateBanksAsync(FormVersion version, FormRecordSealedCapture values, string channel, CancellationToken ct)
    {
        if (version.ReadReading() is not { } reading) return Result.Success();
        var fields = reading.Fields.Where(field => field.Validations.Contains(FormFixedValidation.BankFromAccount))
            .Select(field => field.FieldId).ToHashSet();
        if (fields.Count == 0) return Result.Success();
        var accounts = reading.Fields.Where(field => field.Validations.Contains(FormFixedValidation.CbuCvu))
            .Select(field => values.Plan.Values.GetValueOrDefault(field.FieldId)?.Text)
            .Where(value => FormFixedValidationPolicy.BankCode(value) is not null).Distinct(StringComparer.Ordinal).Take(2).ToArray();
        var accountCode = accounts.Length == 1 ? FormFixedValidationPolicy.BankCode(accounts[0]) : null;
        var snapshot = await banks.LoadAsync(ct);
        foreach (var field in values.Top.ValueFactories.Select(factory => factory(version.Id)).Where(value => fields.Contains(value.FieldId)))
        {
            var name = field.ChoiceLabel ?? field.TextValue;
            var (status, entity) = await banks.ResolveAsync(null, name, snapshot, ct);
            if (status == FormFixedValidationStatus.Valid && entity is not null && (accountCode is null || entity.Code == accountCode)) continue;
            return channel == FormRecord.WebChannel
                ? FormEntryErrors.At($"questions.{field.FieldId:D}", FormRecordErrors.InvalidResponse)
                : FormRecordErrors.InvalidResponse;
        }
        return Result.Success();
    }
}

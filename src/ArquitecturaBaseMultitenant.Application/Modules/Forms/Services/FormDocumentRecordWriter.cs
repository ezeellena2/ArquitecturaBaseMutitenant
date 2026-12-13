using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed record FormReviewedDocumentCapture(FormDocumentCaptureSource Source, Guid Reviewer, string? Signature, Guid? DuplicateOfId)
{
    public override string ToString() => nameof(FormReviewedDocumentCapture);
}

internal sealed record FormDocumentRecordOutcome(FormDocument Document, Guid RecordId, string DisplayNumber);

internal sealed class FormDocumentRecordWriter(FormDocumentRecordPolicy policy, IFormDocumentRecordReader reader,
    IFormDocumentCaptureFileReader originals, FormRecordWriter records, FormRecordFileWriter files,
    FormDocumentCorrectionWriter corrections, IDurableIdempotencyWriter idempotency, FormDocumentNoticeIssuer liveNotices)
{
    internal async Task<Result<FormDocumentRecordOutcome>> WriteAsync(FormDocumentRecordPreparation prepared, FormDocumentRecordRequest request,
        FormWebFileJournal journal, DateTime nowUtc, CancellationToken ct)
    {
        var locked = await policy.LockAsync(prepared, request, journal.Received, nowUtc, ct);
        if (locked.IsFailure) return locked.Error;
        var current = locked.Value;
        var duplicate = await reader.FindDuplicateAsync(current.Document, current.Signature, ct);
        if (duplicate is not null && !request.ConfirmRepeated)
            return Duplicate(await policy.CanAttendAsync(duplicate.Inbox, ct) ? duplicate : null);

        var source = await GetSourceAsync(current, ct);
        if (source.IsFailure) return source.Error;
        var capture = current.Capture with { Files = journal.Received };
        var saved = await records.WriteAsync(new FormRecordWriteRequest(capture)
        {
            ReviewedDocument = new(source.Value, current.Reviewer, current.Signature, duplicate?.DocumentId),
        }, nowUtc, ct);
        if (saved.IsFailure) return saved.Error;
        var outcome = saved.Value;
        var snapshot = outcome.Snapshot;
        var linked = journal.Received.Where(file => !snapshot.HiddenFieldIds.Contains(file.FieldId)).ToArray();
        var attached = await files.AddWithOriginalAsync(outcome, Math.Min(current.MaxFileBytes, outcome.MaxFileBytes), linked, ct, isWeb: true);
        if (attached.IsFailure) return attached.Error;

        var reviewedValues = FormDocumentRecordValuePolicy.Corrections(current.Document, current.Reading, snapshot).ToArray();
        current.Document.RecordReadFields(reviewedValues.Select(value => value.Proposed?.FieldId).OfType<Guid>());
        foreach (var (proposed, confirmed) in reviewedValues)
            corrections.Add(current.Document, proposed, confirmed);
        idempotency.Bind(FormDocumentRecordIdempotencyContributor.ReferenceKind, snapshot.RecordId);
        journal.BeforeCommit(linked);
        liveNotices.Add();
        return new FormDocumentRecordOutcome(current.Document, snapshot.RecordId, FormRecord.FormatDisplayNumber(snapshot.Prefix, snapshot.Number));
    }

    private async Task<Result<FormDocumentCaptureSource>> GetSourceAsync(FormDocumentRecordPreparation current, CancellationToken ct)
    {
        var document = current.Document;
        if (current.Reading.AttachmentFieldId is not { } field) return new FormDocumentCaptureSource(document, null);
        var attachment = await originals.FindAsync(document.Id, document.FileId, field, ct);
        return attachment is null ? FormDocumentErrors.NotFound : new FormDocumentCaptureSource(document, attachment);
    }

    private static Error Duplicate(FormDocumentDuplicateRecordRow? row) =>
        FormDocumentErrors.Duplicate(row is null ? null : new Dictionary<string, object?>
        {
            ["record"] = new FormDocumentRecordResponse(row.DefinitionId, row.RecordId,
                FormRecord.FormatDisplayNumber(row.Prefix, row.Number), row.SubmittedAtUtc),
        });
}

using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormRecordCorrectionWriter(IFormRecordRepository records, IFormRecordCardFileReader details, FormRecordWriter writer,
    FormRecordMutationGuard access, IFormApprovalRepository approvals, FormApprovalNoticeIssuer notices, IAuditLog audit)
{
    private const string Corrected = "Corrected";

    internal async Task<Result<FormRecordCorrectionOutcome>> WriteAsync(FormRecordCorrectionWrite request, DateTime nowUtc, CancellationToken ct)
    {
        var target = request.Target;
        var original = target.Original;
        var formId = original.DefinitionId;
        if (await records.LockStateAsync(formId, ct) is not { } state
            || await records.GetDefinitionAsync(formId, ct) is not { } definition) return FormDefinitionErrors.NotFound;
        if (state.ActiveVersionId != target.Published.VersionId) return FormEntryErrors.VersionChanged;
        if (await records.GetVersionAsync(target.Published.VersionId, ct) is not { } version) return FormDefinitionErrors.NotPublished;

        var retained = await RetainedAsync(original, request.KeepFileIds, version.ReadQuestions(), ct);
        if (retained.IsFailure) return retained.Error;
        var capture = request.Capture with { LocationAccountId = original.LocationAccountId ?? original.RespondentUserId ?? target.ActorId };
        Guid[] accounts = original.RespondentUserId is { } respondentId ? [target.ActorId, respondentId] : [target.ActorId];
        // Estado, catálogos y cuentas en el orden de la carga. La purga personal toma las cuentas antes de la respuesta.
        var prepared = await writer.PrepareCorrectionAsync(version, capture, [.. retained.Value.Select(file => file.FieldId)], accounts,
            await SealedChoicesAsync(original.Id, ct), ct);
        if (prepared.IsFailure) return prepared.Error;
        var actor = await access.AuthorizeAsync(target.Own, lockAccount: true, ct);
        if (actor.IsFailure) return actor.Error;
        if (await records.LockAsync(original.Id, ct) is not { } locked) return FormRecordErrors.NotFound;
        if (FormRecordMutationGuard.CheckRecord(locked, formId, actor.Value, target.Own) is { } invalid) return invalid;
        if (locked.Version != request.Version) throw new ConcurrencyConflictException("The record changed since it was read.");

        if (await approvals.LockLatestAsync(formId, locked.Id, ct) is { State: FormApprovalState.Open } task)
            task.Close();
        var replacement = locked.CreateCorrection(version.Id, request.SourceKey, request.Reason, actor.Value, nowUtc);
        await records.SupersedeAsync(locked, nowUtc, ct);
        // Como la anulación: la auditoría nombra la respuesta que se corrigió.
        audit.Record(AuditAction.Updated, nameof(FormRecord), locked.Id,
            new Dictionary<string, object?>(StringComparer.Ordinal) { [Corrected] = true });
        var written = await writer.PersistAsync(replacement, definition, version, state, prepared.Value, nowUtc, ct);
        notices.Add();
        return new FormRecordCorrectionOutcome(replacement, written, retained.Value);
    }

    // Lo sellado de cada opción de catálogo de la respuesta que se corrige, también dentro del bloque (decisión del dueño, 12/12).
    private async Task<Dictionary<(Guid FieldId, Guid ChoiceId), string>> SealedChoicesAsync(Guid recordId, CancellationToken ct)
    {
        var top = (await records.ListValuesByRecordIdAsync(recordId, ct)).Select(value => (value.FieldId, value.ChoiceId, value.ChoiceFields));
        var rows = (await records.ListRowValuesByRecordIdAsync(recordId, ct)).Select(value => (value.FieldId, value.ChoiceId, value.ChoiceFields));
        var kept = new Dictionary<(Guid FieldId, Guid ChoiceId), string>();
        foreach (var (fieldId, choiceId, fields) in top.Concat(rows))
            if (choiceId is { } choice && fields is not null) kept.TryAdd((fieldId, choice), fields);
        return kept;
    }

    private async Task<Result<FormRecordFileRow[]>> RetainedAsync(FormRecord original, IReadOnlyList<Guid> wanted,
        IReadOnlyList<FormDraftQuestion> active, CancellationToken ct)
    {
        if (wanted.Count == 0) return Array.Empty<FormRecordFileRow>();
        if (await records.GetVersionAsync(original.VersionId, ct) is not { } previous) return FormRecordErrors.NotFound;
        var compatible = FormRecordCorrectionBuilder.CompatibleAttachments(previous.ReadQuestions(), active);
        var selected = wanted.ToHashSet();
        var existing = await details.ListCardFilesAsync([original.Id], ct);
        var retained = existing.Where(file => selected.Contains(file.FileId) && compatible.Contains(file.FieldId)).ToArray();
        return retained.Length == wanted.Count ? retained : FormEntryErrors.AnswersInvalid;
    }
}

internal sealed record FormRecordCorrectionWrite(FormRecordCorrectionTarget Target, uint Version, string Reason, string SourceKey,
    IReadOnlyList<Guid> KeepFileIds, StructuredRecordCapture Capture)
{
    public override string ToString() => nameof(FormRecordCorrectionWrite);
}

internal sealed record FormRecordCorrectionOutcome(FormRecord Record, FormRecordWriteOutcome Written, IReadOnlyList<FormRecordFileRow> Retained)
{
    public override string ToString() => nameof(FormRecordCorrectionOutcome);
}

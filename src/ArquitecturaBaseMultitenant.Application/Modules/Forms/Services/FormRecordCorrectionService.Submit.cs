using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed partial class FormRecordCorrectionService
{
    private async Task<Result<IdempotentReplayResponse<FormRecordCorrectedResponse>>> CorrectCoreAsync(Guid formId, Guid recordId,
        FormRecordCorrectionRequest request, bool own, CancellationToken ct)
    {
        if (requestContext.Request is not { } durable)
            throw new InvalidOperationException("A record correction needs a durable request scope.");
        var reason = FormRecordMutationPolicy.ValidateReason(request.Reason);
        if (reason.IsFailure) return reason.Error;
        if (request.Files.Sum(file => file.Length) > StructuredAnswerRules.MaxFileBytesPerResponse) return FormEntryErrors.TooLarge;
        if (request.Files.Count + request.KeepFileIds.Count > StructuredAnswerRules.MaxFilesPerResponse
            || request.KeepFileIds.Contains(Guid.Empty) || request.KeepFileIds.Distinct().Count() != request.KeepFileIds.Count)
            return FormEntryErrors.AnswersInvalid;

        var target = await resolver.ResolveAsync(formId, recordId, own, ct);
        if (target.IsFailure) return target.Error;
        if (target.Value.Original.Version != request.Version) throw new ConcurrencyConflictException("The record changed since it was read.");
        var version = target.Value.Published;
        if (request.VersionId != version.VersionId) return FormEntryErrors.VersionChanged;
        var questions = FormDraft.QuestionsFromJson(version.QuestionsJson);
        var parsed = FormEntryAnswerPolicy.Parse(request.Answers, formId, version.VersionId, target.Value.Respondent, questions);
        if (parsed.IsFailure) return parsed.Error;

        // Como en la carga web, una misma clave puede pertenecer a dos cuentas de esta organización.
        var sourceKey = FormRecordCorrectionIdempotencyContributor.SourcePrefix(own, target.Value.ActorId) + durable.Key.ToString("N");
        var maxBytes = version.MaxFileBytes ?? FormFileLimits.DefaultFileMiB * FormFileLimits.BytesPerMiB;
        var result = await files.WithWebIntakeAsync<FormRecordCorrectionOutcome>(questions, request.Files, maxBytes, (journal, token) =>
            unitOfWork.ExecuteInTransactionAsync<Result<FormRecordCorrectionOutcome>>(async transaction =>
            {
                var written = await writer.WriteAsync(new FormRecordCorrectionWrite(target.Value, request.Version, reason.Value,
                    sourceKey, request.KeepFileIds, parsed.Value with { Files = journal.Received }), clock.GetUtcNow().UtcDateTime, transaction);
                if (written.IsFailure) return written.Error;
                var submission = written.Value.Written;
                var hidden = submission.Snapshot.HiddenFieldIds.ToHashSet();
                StructuredCapturedFile[] linked = [.. journal.Received.Where(file => !hidden.Contains(file.FieldId))];
                FormRecordFileRow[] retained = [.. written.Value.Retained.Where(file => !hidden.Contains(file.FieldId))];
                var added = files.Add(submission.Snapshot.RecordId, submission.NewQuestions!, submission.MaxFileBytes, linked,
                    isWeb: true, retained: retained);
                if (added.IsFailure) return added.Error;
                if (retained.SingleOrDefault(file => file.IsDocumentOriginal) is { } document
                    && !await files.TryRetainDocumentAsync(submission.Snapshot.RecordId, document.FileId, transaction))
                    return FormDocumentErrors.NotFound;
                idempotency.Bind(FormRecordCorrectionIdempotencyContributor.ReferenceKind, written.Value.Record.Id);
                journal.BeforeCommit(linked);
                return written.Value;
            }, CommitPolicy.OnSuccess, token), ct);
        return result.IsSuccess
            ? FormRecordCorrectionIdempotencyContributor.Response(result.Value.Written.Snapshot, result.Value.Record.Version)
            : result.Error;
    }
}

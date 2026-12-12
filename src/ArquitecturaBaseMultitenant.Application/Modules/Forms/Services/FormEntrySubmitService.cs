using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormEntrySubmitService(FormEntryAccessGuard access, IIdempotentRequestContext requestContext,
    FormRecordWriter writer, FormRecordFileWriter fileWriter, IDurableIdempotencyWriter idempotency,
    IUnitOfWork unitOfWork, TimeProvider clock, ILogger<FormEntrySubmitService> logger) : IFormEntrySubmitService
{
    public Task<Result<IdempotentReplayResponse<FormEntrySubmittedResponse>>> SubmitAsync(Guid formId, FormEntrySubmitRequest request,
        CancellationToken ct) =>
        OperationLog.RunAsync<IdempotentReplayResponse<FormEntrySubmittedResponse>>(logger, clock, "SubmitFormEntry", async () =>
        {
            if (requestContext.Request is not { } durable)
                throw new InvalidOperationException("A form submission needs a durable request scope.");
            if (request.VersionId == Guid.Empty) return FormEntryErrors.AnswersInvalid;
            if (request.Files.Sum(file => file.Length) > StructuredAnswerRules.MaxFileBytesPerResponse)
                return FormEntryErrors.TooLarge;
            if (request.Files.Count > StructuredAnswerRules.MaxFilesPerResponse)
                return FormEntryErrors.AnswersInvalid;

            var entry = await access.ResolveAsync(formId, ct, request.VersionId);
            if (entry.IsFailure) return entry.Error;
            var (version, respondent) = entry.Value;
            var questions = FormDraft.QuestionsFromJson(version.QuestionsJson);
            var parsed = FormEntryAnswerPolicy.Parse(request.Answers, formId, version.VersionId, respondent, questions);
            if (parsed.IsFailure) return parsed.Error;

            var maxBytes = version.MaxFileBytes ?? FormFileLimits.DefaultFileMiB * FormFileLimits.BytesPerMiB;
            var result = await fileWriter.WithWebIntakeAsync<FormStoredRecordSnapshotRow>(questions, request.Files, maxBytes, (journal, token) =>
                unitOfWork.ExecuteInTransactionAsync<Result<FormStoredRecordSnapshotRow>>(async c =>
                {
                    var outcome = await writer.WriteAsync(new FormRecordWriteRequest(parsed.Value with { Files = journal.Received }, durable.Key),
                        clock.GetUtcNow().UtcDateTime, c);
                    if (outcome.IsFailure) return outcome.Error;
                    if (outcome.Value.NewQuestions is not { } visible) return FormRecordErrors.ReplayConflict;
                    var snapshot = outcome.Value.Snapshot;
                    var hidden = snapshot.HiddenFieldIds.ToHashSet();
                    StructuredCapturedFile[] linked = [.. journal.Received.Where(file => !hidden.Contains(file.FieldId))];
                    var added = fileWriter.Add(snapshot.RecordId, visible, outcome.Value.MaxFileBytes, linked, isWeb: true);
                    if (added.IsFailure) return added.Error;
                    idempotency.Bind(FormEntryIdempotencyContributor.ReferenceKind, snapshot.RecordId);
                    journal.BeforeCommit(linked);
                    return snapshot;
                }, CommitPolicy.OnSuccess, token), ct);
            return result.IsSuccess ? FormEntryIdempotencyContributor.Response(result.Value) : result.Error;
        });
}

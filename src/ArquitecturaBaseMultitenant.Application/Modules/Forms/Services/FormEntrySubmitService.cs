using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormEntrySubmitService(FormEntryAccessGuard access, IIdempotentRequestContext requestContext,
    FormRecordWriter writer, FormRecordFileWriter fileWriter, IFileIntake intake, IDurableIdempotencyWriter idempotency,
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

            var received = new List<StructuredCapturedFile>();
            IReadOnlyList<StructuredCapturedFile> linked = [];
            var commitMayHaveSucceeded = false;
            var confirmed = false;
            try
            {
                var maxBytes = version.MaxFileBytes ?? FormFileLimits.DefaultFileMiB * FormFileLimits.BytesPerMiB;
                var files = await IntakeAsync(questions, request.Files, maxBytes, received, ct);
                if (files.IsFailure) return files.Error;
                var result = await unitOfWork.ExecuteInTransactionAsync<Result<FormStoredRecordSnapshotRow>>(async c =>
                {
                    var outcome = await writer.WriteAsync(new FormRecordWriteRequest(parsed.Value with { Files = received }, durable.Key),
                        clock.GetUtcNow().UtcDateTime, c);
                    if (outcome.IsFailure) return outcome.Error;
                    if (outcome.Value.NewQuestions is not { } visible) return FormRecordErrors.ReplayConflict;
                    var snapshot = outcome.Value.Snapshot;
                    var hidden = snapshot.HiddenFieldIds.ToHashSet();
                    linked = [.. received.Where(file => !hidden.Contains(file.FieldId))];
                    var added = fileWriter.Add(snapshot.RecordId, visible, outcome.Value.MaxFileBytes, linked, isWeb: true);
                    if (added.IsFailure) return added.Error;
                    idempotency.Bind(FormEntryIdempotencyContributor.ReferenceKind, snapshot.RecordId);
                    commitMayHaveSucceeded = true;
                    return snapshot;
                }, CommitPolicy.OnSuccess, ct);
                confirmed = result.IsSuccess;
                if (!confirmed) commitMayHaveSucceeded = false;
                return result.IsSuccess ? FormEntryIdempotencyContributor.Response(result.Value) : result.Error;
            }
            finally
            {
                if (confirmed) await fileWriter.ConfirmAsync(linked);
                // Si se perdió la confirmación de PostgreSQL, el diario resuelve solo los archivos que pudo vincular.
                var retained = commitMayHaveSucceeded
                    ? linked.Select(file => file.File.StorageKey).ToHashSet(StringComparer.Ordinal)
                    : new HashSet<string>(StringComparer.Ordinal);
                await fileWriter.DiscardAsync(received, retained);
            }
        });

    private async Task<Result> IntakeAsync(IReadOnlyList<FormDraftQuestion> questions, IReadOnlyList<FormEntryFileInput> files,
        long maxBytes, List<StructuredCapturedFile> received, CancellationToken ct)
    {
        var fields = questions.Where(question => question.Type is FormQuestionType.Photo or FormQuestionType.Document)
            .ToDictionary(question => question.FieldId);
        var positions = new Dictionary<Guid, int>();
        foreach (var file in files)
        {
            if (!file.PartName.StartsWith("file.", StringComparison.Ordinal)
                || !Guid.TryParseExact(file.PartName.AsSpan(5), "D", out var fieldId)
                || !fields.TryGetValue(fieldId, out var question)) return FormEntryErrors.AnswersInvalid;
            var position = positions.GetValueOrDefault(fieldId);
            var path = $"questions.{fieldId:D}";
            if (file.Length <= 0 || file.Length > maxBytes || position >= question.MaxFiles)
                return RejectedFile(path);
            using var stream = file.OpenRead();
            var verified = await intake.IntakeAsync(StructuredAnswerRules.RecordFileUse, stream,
                new DeclaredFile(file.FileName, file.MediaType, file.Length), maxBytes, ct);
            if (verified.File is not { } uploaded) return RejectedFile(path);
            received.Add(new StructuredCapturedFile(fieldId, position, uploaded));
            positions[fieldId] = position + 1;
        }
        return Result.Success();
    }

    private static Error RejectedFile(string path) =>
        FormEntryErrors.At(path, FormRecordErrors.FileRejected);
}

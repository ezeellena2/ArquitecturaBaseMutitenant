using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Services.Files;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>Los objetos ya verificados se vinculan en la UoW de captura. El diario se resuelve fuera de ella.</summary>
internal sealed partial class FormRecordFileWriter(StoredFileWriter storedFiles, IFormRecordFileRepository repository,
    IFormRecordFileReader reader, IFileIntake intake, ITenantContext tenant, ILogger<FormRecordFileWriter> logger)
{
    public Result Add(Guid recordId, IReadOnlyList<FormDraftQuestion> questions, int maxFileBytes,
        IReadOnlyList<StructuredCapturedFile> files, bool isWeb = false, IReadOnlyList<FormRecordFileRow>? retained = null)
    {
        var count = files.Count + (retained?.Count ?? 0);
        if (count > StructuredAnswerRules.MaxFilesPerResponse) return FormRecordErrors.InvalidResponse;

        var byField = files.ToLookup(file => file.FieldId);
        var retainedByField = retained?.ToLookup(file => file.FieldId);
        var seenKeys = new HashSet<string>(StringComparer.Ordinal);
        long totalBytes = 0;
        var accepted = new List<FormRecordFileWrite>(count);
        foreach (var question in questions)
        {
            var types = question.Type switch
            {
                FormQuestionType.Photo => StructuredAnswerRules.PhotoMediaTypes,
                FormQuestionType.Document => StructuredAnswerRules.DocumentMediaTypes,
                _ => null,
            };
            if (types is null) continue;
            var group = byField[question.FieldId].OrderBy(file => file.Position).ToArray();
            var kept = retainedByField?[question.FieldId].OrderBy(file => file.Position).ToArray() ?? [];
            var fieldCount = group.Length + kept.Length;
            if (question.MinFiles is not { } min || question.MaxFiles is not { } max || fieldCount < min || fieldCount > max)
                return InvalidFile(question.FieldId, isWeb);
            for (var position = 0; position < kept.Length; position++)
            {
                var file = kept[position];
                if (!types.Contains(file.MediaType, StringComparer.Ordinal) || file.ByteLength <= 0 || file.ByteLength > maxFileBytes)
                    return InvalidFile(question.FieldId, isWeb);
                totalBytes += file.ByteLength;
                accepted.Add(new FormRecordFileWrite(question.FieldId, (short)position, file.FileId, null));
            }
            for (var position = 0; position < group.Length; position++)
            {
                var entry = group[position];
                var file = entry.File;
                if (entry.Position != position || file.Use != StructuredAnswerRules.RecordFileUse
                    || file.OrganizationId != tenant.RequiredTenantId || !types.Contains(file.MediaType, StringComparer.Ordinal)
                    || file.ByteLength <= 0 || file.ByteLength > maxFileBytes || !seenKeys.Add(file.StorageKey))
                    return InvalidFile(question.FieldId, isWeb);
                totalBytes += file.ByteLength;
                accepted.Add(new FormRecordFileWrite(question.FieldId, (short)(kept.Length + position), null, file));
            }
        }
        if (accepted.Count != count || totalBytes > StructuredAnswerRules.MaxFileBytesPerResponse)
            return FormRecordErrors.InvalidResponse;

        foreach (var entry in accepted)
        {
            var fileId = entry.RetainedId ?? storedFiles.Add(entry.Uploaded!).Id;
            repository.Add(FormRecordFile.Create(recordId, entry.FieldId, entry.Position, fileId));
        }
        return Result.Success();
    }

    internal async Task<Result> AddWithOriginalAsync(FormRecordWriteOutcome outcome, int maxFileBytes,
        IReadOnlyList<StructuredCapturedFile> uploads, CancellationToken ct, bool isWeb = false)
    {
        if (outcome.NewQuestions is not { } questions) return FormRecordErrors.ReplayConflict;
        var snapshot = outcome.Snapshot;
        FormRecordFileRow[] original = outcome.RetainedDocument is { } file && !snapshot.HiddenFieldIds.Contains(file.FieldId)
            ? [new(snapshot.RecordId, file.FieldId, 0, file.FileId, file.FileName, file.MediaType, file.ByteLength, file.HasThumbnail)] : [];
        var added = Add(snapshot.RecordId, questions, maxFileBytes, uploads, isWeb, retained: original);
        if (added.IsFailure) return added;
        return original.Length == 0 || await TryRetainDocumentAsync(snapshot.RecordId, original[0].FileId, ct)
            ? Result.Success() : FormDocumentErrors.NotFound;
    }

    internal Task<bool> TryRetainDocumentAsync(Guid recordId, Guid fileId, CancellationToken ct) =>
        storedFiles.TryRetainAsync(fileId, StructuredAnswerRules.RecordFileUse, recordId, ct);

    private sealed record FormRecordFileWrite(Guid FieldId, short Position, Guid? RetainedId, VerifiedFile? Uploaded);

    public async Task<Result<T>> WithWebIntakeAsync<T>(IReadOnlyList<FormDraftQuestion> questions, IReadOnlyList<FormEntryFileInput> files,
        long maxBytes, Func<FormWebFileJournal, CancellationToken, Task<Result<T>>> write, CancellationToken ct)
    {
        var received = new List<StructuredCapturedFile>();
        var journal = new FormWebFileJournal(received);
        var confirmed = false;
        try
        {
            var uploaded = await IntakeWebAsync(questions, files, maxBytes, received, ct);
            if (uploaded.IsFailure) return uploaded.Error;
            var result = await write(journal, ct);
            confirmed = result.IsSuccess;
            if (!confirmed) journal.Rollback();
            return result;
        }
        finally
        {
            var linked = journal.Linked ?? [];
            if (confirmed) await ConfirmAsync(linked);
            // Una confirmación de PostgreSQL perdida deja al diario resolver qué archivos quedaron vinculados.
            await DiscardAsync(received, linked.Select(file => file.File.StorageKey).ToHashSet(StringComparer.Ordinal));
        }
    }

    private async Task<Result> IntakeWebAsync(IReadOnlyList<FormDraftQuestion> questions, IReadOnlyList<FormEntryFileInput> files,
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
            if (file.Length <= 0 || file.Length > maxBytes || position >= question.MaxFiles)
                return InvalidFile(fieldId, isWeb: true);
            using var stream = file.OpenRead();
            var verified = await intake.IntakeAsync(StructuredAnswerRules.RecordFileUse, stream,
                new DeclaredFile(file.FileName, file.MediaType, file.Length), maxBytes, ct);
            if (verified.File is not { } uploaded) return InvalidFile(fieldId, isWeb: true);
            received.Add(new StructuredCapturedFile(fieldId, position, uploaded));
            positions[fieldId] = position + 1;
        }
        return Result.Success();
    }

    private static Error InvalidFile(Guid fieldId, bool isWeb) => isWeb
        ? FormEntryErrors.At($"questions.{fieldId:D}", FormRecordErrors.FileRejected)
        : FormRecordErrors.InvalidResponse;

    public async Task<bool> MatchesAsync(Guid recordId, IReadOnlyList<StructuredRecordFileFingerprint> expected,
        CancellationToken ct, Guid? retainedSourceFieldId = null)
    {
        var stored = await reader.ListFingerprintsAsync(recordId, ct);
        return Matches(WithoutSource(stored, retainedSourceFieldId), expected);
    }

    public async Task<bool> MatchesCaptureAsync(Guid recordId, IReadOnlyList<StructuredCapturedFile> incoming,
        HashSet<string> retainedKeys, CancellationToken ct, Guid? retainedSourceFieldId = null)
    {
        var stored = await reader.ListFingerprintsAsync(recordId, ct);
        retainedKeys.UnionWith(stored.Select(file => file.StorageKey));
        var expected = incoming.Select(entry => new StructuredRecordFileFingerprint(entry.FieldId, entry.Position,
            entry.File.Sha256, entry.File.FileName, entry.File.ByteLength)).ToArray();
        return Matches(WithoutSource(stored, retainedSourceFieldId), expected);
    }

    private static IReadOnlyList<FormRecordFileFingerprintRow> WithoutSource(IReadOnlyList<FormRecordFileFingerprintRow> files,
        Guid? retainedFieldId) => retainedFieldId is null ? files
        : [.. files.Where(file => !file.IsDocumentOriginal || file.FieldId != retainedFieldId)];

    private static bool Matches(IReadOnlyList<FormRecordFileFingerprintRow> stored,
        IReadOnlyList<StructuredRecordFileFingerprint> expected)
    {
        if (stored.Count != expected.Count) return false;
        var remaining = stored.ToDictionary(file => (file.FieldId, (int)file.Position));
        foreach (var file in expected)
        {
            if (!remaining.Remove((file.FieldId, file.Position), out var previous)
                || !string.Equals(previous.Sha256, file.Sha256, StringComparison.Ordinal)
                || !string.Equals(previous.FileName, file.FileName, StringComparison.Ordinal)
                || (file.ByteLength is { } size && previous.ByteLength != size))
                return false;
        }
        return true;
    }

    public Task ConfirmAsync(IReadOnlyList<StructuredCapturedFile> files) =>
        FinishAsync(files, intake.ConfirmAsync);

    public Task DiscardAsync(IReadOnlyList<StructuredCapturedFile> files, HashSet<string> retainedKeys) =>
        FinishAsync(files.Where(file => !retainedKeys.Contains(file.File.StorageKey)), intake.DiscardAsync);

    private async Task FinishAsync(IEnumerable<StructuredCapturedFile> files, Func<VerifiedFile, CancellationToken, Task> action)
    {
        foreach (var entry in files)
        {
            if (entry.File.OrganizationId != tenant.TenantId) continue;
            try
            {
                await action(entry.File, CancellationToken.None);
            }
            catch (Exception exception)
            {
                // La red de seguridad resuelve lo que conserve el diario. Nunca cambia el resultado de la captura.
                LogFileJournalActionFailed(logger, exception.GetType().Name);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "A form file remains pending after a journal operation ({ExceptionType})")]
    private static partial void LogFileJournalActionFailed(ILogger logger, string exceptionType);
}

internal sealed class FormWebFileJournal(IReadOnlyList<StructuredCapturedFile> received)
{
    internal IReadOnlyList<StructuredCapturedFile> Received { get; } = received;
    internal IReadOnlyList<StructuredCapturedFile>? Linked { get; private set; }

    internal void BeforeCommit(IReadOnlyList<StructuredCapturedFile> linked) => Linked = linked;
    internal void Rollback() => Linked = null;
}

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
        IReadOnlyList<StructuredCapturedFile> files, bool isWeb = false)
    {
        if (files.Count > StructuredAnswerRules.MaxFilesPerResponse) return FormRecordErrors.InvalidResponse;

        var byField = files.ToLookup(file => file.FieldId);
        var seenKeys = new HashSet<string>(StringComparer.Ordinal);
        long totalBytes = 0;
        var matchedCount = 0;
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
            if (question.MinFiles is not { } min || question.MaxFiles is not { } max || group.Length < min || group.Length > max)
                return InvalidFile(question.FieldId, isWeb);
            for (var position = 0; position < group.Length; position++)
            {
                var entry = group[position];
                var file = entry.File;
                if (entry.Position != position || file.Use != StructuredAnswerRules.RecordFileUse
                    || file.OrganizationId != tenant.RequiredTenantId || !types.Contains(file.MediaType, StringComparer.Ordinal)
                    || file.ByteLength <= 0 || file.ByteLength > maxFileBytes || !seenKeys.Add(file.StorageKey))
                    return InvalidFile(question.FieldId, isWeb);
                totalBytes += file.ByteLength;
            }
            matchedCount += group.Length;
        }
        if (matchedCount != files.Count || totalBytes > StructuredAnswerRules.MaxFileBytesPerResponse)
            return FormRecordErrors.InvalidResponse;

        foreach (var entry in files)
        {
            var stored = storedFiles.Add(entry.File);
            repository.Add(FormRecordFile.Create(recordId, entry.FieldId, (short)entry.Position, stored.Id));
        }
        return Result.Success();
    }

    private static Error InvalidFile(Guid fieldId, bool isWeb) => isWeb
        ? FormEntryErrors.At($"questions.{fieldId:D}", FormRecordErrors.FileRejected)
        : FormRecordErrors.InvalidResponse;

    public async Task<bool> MatchesAsync(Guid recordId, IReadOnlyList<StructuredRecordFileFingerprint> expected,
        CancellationToken ct)
    {
        var stored = await reader.ListFingerprintsAsync(recordId, ct);
        return Matches(stored, expected);
    }

    public async Task<bool> MatchesCaptureAsync(Guid recordId, IReadOnlyList<StructuredCapturedFile> incoming,
        HashSet<string> retainedKeys, CancellationToken ct)
    {
        var stored = await reader.ListFingerprintsAsync(recordId, ct);
        retainedKeys.UnionWith(stored.Select(file => file.StorageKey));
        var expected = incoming.Select(entry => new StructuredRecordFileFingerprint(entry.FieldId, entry.Position,
            entry.File.Sha256, entry.File.FileName, entry.File.ByteLength)).ToArray();
        return Matches(stored, expected);
    }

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

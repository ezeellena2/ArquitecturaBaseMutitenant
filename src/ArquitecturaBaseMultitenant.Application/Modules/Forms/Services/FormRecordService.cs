using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;
using FormsUniqueKeys = ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence.UniqueKeys;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// Captura una respuesta verificada de un canal externo en una única UoW (E14, §6.7 y B9): exige el módulo habilitado, emite el número
/// correlativo bajo bloqueo de <c>FormDefinitionStates</c> y garantiza idempotencia ante reintentos por <c>SourceKey</c>.
/// </summary>
internal sealed class FormRecordService(
    IFeatureService features,
    IFormReader formReader,
    IAccountCultureReader cultures,
    FormRecordWriter writer,
    FormRecordFileWriter fileWriter,
    FormRecordCardBuilder cardBuilder,
    IUnitOfWork unitOfWork,
    TimeProvider clock,
    ILogger<FormRecordService> logger) : IFormRecordService
{
    private const string FeatureKey = "forms";

    public Task<Result<StructuredRecordReceipt>> CaptureAsync(StructuredRecordCapture capture, CancellationToken ct) =>
        OperationLog.RunAsync<StructuredRecordReceipt>(logger, clock, "CaptureFormRecord", async () =>
        {
            ArgumentNullException.ThrowIfNull(capture);
            var retained = new HashSet<string>(StringComparer.Ordinal);
            var mayHaveCommitted = false;
            var confirmed = false;
            try
            {
                if (!await features.IsEnabledAsync(FeatureKey, ct))
                    return FormRecordErrors.NotAllowed;
                var culture = await ResolveCultureAsync(capture, ct);
                Result<FormStoredRecordSnapshotRow> written;
                try
                {
                    var nowUtc = clock.GetUtcNow().UtcDateTime;
                    written = await unitOfWork.ExecuteInTransactionAsync<Result<FormStoredRecordSnapshotRow>>(async innerCt =>
                    {
                        var result = await writer.WriteAsync(capture, nowUtc, innerCt);
                        if (result.IsFailure) return result.Error;
                        var outcome = result.Value;
                        if (outcome.NewQuestions is not { } questions)
                            return await MatchCaptureAsync(outcome.Snapshot, capture, retained, innerCt);

                        var linked = fileWriter.Add(outcome.Snapshot.RecordId, questions, outcome.MaxFileBytes, capture.Files);
                        if (linked.IsFailure) return linked.Error;
                        mayHaveCommitted = capture.Files.Count != 0;
                        return outcome.Snapshot;
                    }, CommitPolicy.OnSuccess, ct);
                    confirmed = written.IsSuccess && mayHaveCommitted;
                }
                catch (UniqueConstraintViolationException exception) when (exception.ConstraintName == FormsUniqueKeys.FormRecordSourceKey)
                {
                    var raced = await formReader.FindRecordBySourceKeyAsync(capture.SourceKey, ct);
                    if (raced is null) return FormRecordErrors.ReplayConflict;
                    written = await MatchCaptureAsync(raced, capture, retained, ct);
                    mayHaveCommitted = false;
                }

                if (written.IsFailure) return written.Error;
                return await BuildReceiptAsync(written.Value, culture, ct);
            }
            finally
            {
                if (confirmed) await fileWriter.ConfirmAsync(capture.Files);
                // Si se perdió la confirmación de PostgreSQL, el diario comprueba la propiedad cuando vuelva a conectar.
                else if (!mayHaveCommitted) await fileWriter.DiscardAsync(capture.Files, retained);
            }
        });

    public Task<Result<StructuredRecordReceipt?>> TryReplayAsync(StructuredRecordCapture capture,
        IReadOnlyList<StructuredRecordFileFingerprint> expectedFiles, CancellationToken ct) =>
        OperationLog.RunAsync<StructuredRecordReceipt?>(logger, clock, "ReplayFormRecord", async () =>
        {
            ArgumentNullException.ThrowIfNull(capture);
            if (string.IsNullOrWhiteSpace(capture.SourceKey) || capture.VersionId == Guid.Empty)
                return FormRecordErrors.InvalidResponse;
            var snapshot = await formReader.FindRecordBySourceKeyAsync(capture.SourceKey, ct);
            if (snapshot is null) return Result.Success<StructuredRecordReceipt?>(null);
            if (!FormRecordWriter.MatchesExistingSnapshot(snapshot, capture)
                || !await fileWriter.MatchesAsync(snapshot.RecordId, expectedFiles, ct))
                return FormRecordErrors.ReplayConflict;

            var culture = await ResolveCultureAsync(capture, ct);
            return await BuildReceiptAsync(snapshot, culture, ct);
        });

    private async Task<Result<FormStoredRecordSnapshotRow>> MatchCaptureAsync(FormStoredRecordSnapshotRow snapshot,
        StructuredRecordCapture capture, HashSet<string> retained, CancellationToken ct)
    {
        var sameFiles = await fileWriter.MatchesCaptureAsync(snapshot.RecordId, capture.Files, retained, ct);
        return sameFiles && FormRecordWriter.MatchesExistingSnapshot(snapshot, capture)
            ? snapshot
            : FormRecordErrors.ReplayConflict;
    }

    private async Task<string?> ResolveCultureAsync(StructuredRecordCapture capture, CancellationToken ct) =>
        !string.IsNullOrWhiteSpace(capture.Culture)
            ? capture.Culture
            : capture.Respondent.UserId is { } userId && userId != Guid.Empty
                ? await cultures.FindByUserIdAsync(userId, ct)
                : null;

    private async Task<StructuredRecordReceipt> BuildReceiptAsync(FormStoredRecordSnapshotRow snapshot, string? culture, CancellationToken ct)
    {
        var cards = await cardBuilder.BuildCardsAsync([snapshot], canReadValues: true, culture, ct);
        var card = cards[0];
        return new StructuredRecordReceipt(snapshot.RecordId, snapshot.Number, card.DisplayNumber, card);
    }
}

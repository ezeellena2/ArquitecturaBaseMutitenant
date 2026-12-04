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
            if (!await features.IsEnabledAsync(FeatureKey, ct))
            {
                return FormRecordErrors.NotAllowed;
            }

            var cultureName = !string.IsNullOrWhiteSpace(capture.Culture)
                ? capture.Culture
                : capture.Respondent.UserId is { } userId && userId != Guid.Empty
                    ? await cultures.FindByUserIdAsync(userId, ct)
                    : null;

            Result<FormStoredRecordSnapshotRow> written;
            try
            {
                var nowUtc = clock.GetUtcNow().UtcDateTime;
                written = await unitOfWork.ExecuteInTransactionAsync(
                    innerCt => writer.WriteAsync(capture, nowUtc, innerCt),
                    CommitPolicy.OnSuccess,
                    ct);
            }
            catch (UniqueConstraintViolationException exception) when (exception.ConstraintName == FormsUniqueKeys.FormRecordSourceKey)
            {
                var raced = await formReader.FindRecordBySourceKeyAsync(capture.SourceKey, ct);
                if (raced is null) return FormRecordErrors.ReplayConflict;
                if (!FormRecordWriter.MatchesExistingSnapshot(raced, capture)) return FormRecordErrors.ReplayConflict;
                written = raced;
            }

            if (written.IsFailure)
            {
                return written.Error;
            }

            var snapshot = written.Value;
            var cards = await cardBuilder.BuildCardsAsync([snapshot], canReadValues: true, cultureName, ct);
            var card = cards[0];
            return new StructuredRecordReceipt(snapshot.RecordId, snapshot.Number, card.DisplayNumber, card);
        });
}

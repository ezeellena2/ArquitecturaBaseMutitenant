using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormDocumentRecordService(FormDocumentRecordPolicy policy, FormDocumentRecordWriter writer,
    FormRecordFileWriter files, IAuditLog audit, IUnitOfWork transactions, TimeProvider clock,
    ILogger<FormDocumentRecordService> logger) : IFormDocumentRecordService
{
    public Task<Result<IdempotentReplayResponse<FormDocumentRecordedResponse>>> RecordAsync(Guid documentId,
        FormDocumentRecordRequest request, CancellationToken ct) =>
        OperationLog.RunAsync<IdempotentReplayResponse<FormDocumentRecordedResponse>>(logger, clock, "RecordFormDocument", async () =>
        {
            ArgumentNullException.ThrowIfNull(request);
            if (request.Files.Count > StructuredAnswerRules.MaxFilesPerResponse) return FormEntryErrors.AnswersInvalid;
            if (request.Files.Sum(file => file.Length) > StructuredAnswerRules.MaxFileBytesPerResponse) return FormEntryErrors.TooLarge;
            var prepared = await policy.PrepareAsync(documentId, request, clock.GetUtcNow().UtcDateTime, ct);
            if (prepared.IsFailure) return prepared.Error;
            var initial = prepared.Value;
            var saved = await files.WithWebIntakeAsync(initial.Version.ReadQuestions(), request.Files, initial.MaxFileBytes,
                (journal, token) => transactions.ExecuteInTransactionAsync(async inner =>
                {
                    var recorded = await writer.WriteAsync(initial, request, journal, clock.GetUtcNow().UtcDateTime, inner);
                    if (recorded.IsSuccess)
                        audit.Record(AuditAction.Updated, nameof(FormDocument), recorded.Value.Document.Id,
                            new Dictionary<string, object?>(StringComparer.Ordinal) { [nameof(FormDocumentState.Confirmed)] = true });
                    return recorded;
                }, CommitPolicy.OnSuccess, token), ct);
            return saved.IsFailure ? saved.Error : FormDocumentRecordIdempotencyContributor.Response(saved.Value.RecordId,
                saved.Value.DisplayNumber, saved.Value.Document.Version);
        });
}

using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormDocumentReadStateService(FormDocumentReadingWriter writer, IStructuredDocumentConversation conversation,
    FormDocumentTopicWriter topics, IUnitOfWork unitOfWork, TimeProvider clock,
    ILogger<FormDocumentReadStateService> logger) : IFormDocumentReadStateService
{
    public Task<Result<bool>> BeginAsync(Guid documentId, StructuredRecipient sender, string timeZoneId, CancellationToken ct,
        StructuredDocumentOrigin? origin = null) =>
        OperationLog.RunAsync<bool>(logger, clock, "BeginFormDocumentRead", () => unitOfWork.ExecuteInTransactionAsync(
            async token => await writer.BeginAsync(documentId, sender, timeZoneId, token, await LockReplyAsync(origin, token)),
            CommitPolicy.OnSuccess, ct));

    public Task<Result<bool>> MarkProviderAttemptAsync(Guid documentId, CancellationToken ct) =>
        OperationLog.RunAsync<bool>(logger, clock, "MarkFormDocumentReadAttempt", () => unitOfWork.ExecuteInTransactionAsync(
            token => writer.MarkProviderAttemptAsync(documentId, token), CommitPolicy.OnSuccess, ct));

    public Task<Result> StopAsync(Guid documentId, FormDocumentUnreadReason? reason, bool onlyBeforeClassification, int? pageCount,
        Guid? operationId, bool pdfReadLimitExceeded, CancellationToken ct, StructuredDocumentOrigin? origin = null,
        StructuredDocumentMessageKind? message = null) =>
        OperationLog.RunAsync(logger, clock, "StopFormDocumentRead", () => unitOfWork.ExecuteInTransactionAsync(
            async token => await writer.StopAsync(documentId, reason, onlyBeforeClassification, pageCount, operationId, pdfReadLimitExceeded,
                token, message is null ? null : await LockReplyAsync(origin, token), message),
            CommitPolicy.OnSuccess, ct));

    public Task<Result> SaveClassificationAsync(ReadFormDocument job, string hash, StructuredDocumentClassification classification,
        IReadOnlyList<FormDocumentCandidate> candidates, CancellationToken ct, StructuredDocumentOrigin? origin = null) =>
        OperationLog.RunAsync(logger, clock, "SaveFormDocumentClassification", () => unitOfWork.ExecuteInTransactionAsync(
            async token =>
            {
                var result = await writer.SaveClassificationAsync(job, hash, classification, candidates, token, await LockReplyAsync(origin, token));
                if (result.IsFailure) return Result.Failure(result.Error);
                if (result.Value && origin is not null) await topics.RecordAsync(job.DocumentId, origin, classification.Topic,
                    clock.GetUtcNow().UtcDateTime, token);
                return Result.Success();
            }, CommitPolicy.OnSuccess, ct));

    public Task<Result> SaveExtractionAsync(ExtractFormDocument job, FormDocumentCandidate candidate,
        IReadOnlyList<FormDocumentCheckedValue> values, FormDocumentLimits limits, CancellationToken ct,
        StructuredDocumentOrigin? origin = null, string? explanation = null) =>
        OperationLog.RunAsync(logger, clock, "SaveFormDocumentExtraction", () => unitOfWork.ExecuteInTransactionAsync(
            async token => await writer.SaveExtractionAsync(job, candidate, values, limits, token, await LockReplyAsync(origin, token), explanation),
            CommitPolicy.OnSuccess, ct));

    public Task<Result> CancelReclassificationAsync(Guid documentId, Guid operationId, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "CancelFormDocumentReclassification", () => unitOfWork.ExecuteInTransactionAsync(
            token => writer.CancelReclassificationAsync(documentId, operationId, token), CommitPolicy.OnSuccess, ct));

    public Task<Result> SaveSpreadsheetAsync(ReadFormDocument job, string hash, FormDocumentCandidate candidate,
        IReadOnlyList<FormDocumentSheetValueRow> rows, int maximumAutomaticRows, CancellationToken ct, StructuredDocumentOrigin? origin = null) =>
        OperationLog.RunAsync(logger, clock, "SaveFormDocumentSpreadsheet", () => unitOfWork.ExecuteInTransactionAsync(
            async token => await writer.SaveSpreadsheetAsync(job, hash, candidate, rows, maximumAutomaticRows, token,
                await LockReplyAsync(origin, token)), CommitPolicy.OnSuccess, ct));

    private Task<IStructuredDocumentReply?> LockReplyAsync(StructuredDocumentOrigin? origin, CancellationToken ct) =>
        origin is null ? Task.FromResult<IStructuredDocumentReply?>(null) : conversation.LockReplyAsync(origin, ct);
}

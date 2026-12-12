using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Common;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormRecordVoidService(FormRecordMutationGuard access, IFormRecordRepository records,
    IFormApprovalRepository approvals, FormApprovalNoticeIssuer notices, IAuditLog audit, IUnitOfWork uow, TimeProvider clock,
    ILogger<FormRecordVoidService> logger) : IFormRecordVoidService
{
    public Task<Result<VersionResponse>> VoidAsync(Guid formId, Guid recordId, FormRecordVoidRequest request, bool own,
        CancellationToken ct) => OperationLog.RunAsync<VersionResponse>(logger, clock, "VoidFormRecord", async () =>
        {
            var reason = FormRecordMutationPolicy.ValidateReason(request.Reason);
            if (reason.IsFailure) return reason.Error;

            var saved = await uow.ExecuteInTransactionAsync<Result<FormRecord>>(async token =>
            {
                var actor = await access.AuthorizeAsync(own, lockAccount: true, token);
                if (actor.IsFailure) return actor.Error;
                if (await records.LockAsync(recordId, token) is not { } record) return FormRecordErrors.NotFound;
                if (FormRecordMutationGuard.CheckRecord(record, formId, actor.Value, own) is { } unavailable) return unavailable;
                if (record.Version != request.Version)
                    throw new ConcurrencyConflictException("The record changed since it was read.");

                if (await approvals.LockLatestAsync(formId, recordId, token) is { State: FormApprovalState.Open } task)
                    task.Close();
                record.Void(actor.Value, reason.Value, clock.GetUtcNow().UtcDateTime);
                audit.Record(AuditAction.Updated, nameof(FormRecord), record.Id,
                    new Dictionary<string, object?>(StringComparer.Ordinal) { [nameof(FormRecordState.Voided)] = true });
                notices.Add();
                return record;
            }, CommitPolicy.OnSuccess, ct);

            return VersionResponse.Of(saved);
        });
}

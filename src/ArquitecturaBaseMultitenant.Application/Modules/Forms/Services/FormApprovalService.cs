using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>Decide una solicitud una sola vez: bloquea a las personas antes que a la respuesta y avisa en la misma transacción.</summary>
internal sealed class FormApprovalService(IFormRecordRepository records, IFormApprovalRepository approvals,
    ICurrentUser currentUser, IRequestValidator validator, FormActionRoleGuard roles,
    FormActionPlanBuilder plan, FormApprovalNoticeIssuer notices, IUnitOfWork unitOfWork, TimeProvider clock,
    ILogger<FormApprovalService> logger) : IFormApprovalService
{
    private static readonly Error Forbidden = Error.Forbidden("Http.Forbidden", "You do not have permission to decide this approval.");

    public Task<Result<FormApprovalDecisionResponse>> DecideAsync(Guid definitionId, Guid recordId, FormApprovalDecisionRequest request,
        CancellationToken ct) =>
        OperationLog.RunAsync<FormApprovalDecisionResponse>(logger, clock, "DecideFormApproval", async () =>
        {
            if (await validator.ValidateAsync(request, ct) is { } invalid) return invalid;
            if (currentUser is not { Access: Access.Business, UserId: { } userId }) return Forbidden;

            var saved = await unitOfWork.ExecuteInTransactionAsync<Result<(FormApprovalTask Task, FormRecordState State)>>(async token =>
            {
                var approver = await roles.LockApproverAsync(userId, recordId, token);
                if (approver.IsFailure) return approver.Error;
                if (!approver.Value) return Forbidden;

                var record = await records.LockAsync(recordId, token);
                if (record is null || record.DefinitionId != definitionId
                    || await approvals.LockLatestAsync(definitionId, recordId, token) is not { } task)
                    return FormApprovalErrors.NotFound;

                var heldRoles = await roles.ApprovalRolesAsync(userId, token);
                if (heldRoles is null) return Forbidden;
                if (!heldRoles.Contains(task.RoleId)) return FormApprovalErrors.RoleRequired;
                if (await roles.ExcludesAsync(task, record, userId, token))
                    return FormApprovalErrors.OwnRecord;
                if (task.State != FormApprovalState.Open || record.State != FormRecordState.PendingApproval)
                    return FormApprovalErrors.AlreadyDecided;
                if (request.Version != task.Version)
                    throw new ConcurrencyConflictException("The approval changed since it was read.");

                var approved = request.Decision == FormApprovalDecision.Approve;
                var reason = string.IsNullOrWhiteSpace(request.Reason) ? null : request.Reason;
                if (!approved && task.RejectReasonRequired && reason is null)
                    return FieldErrors.On(FormApprovalErrors.ReasonRequired, nameof(request.Reason));

                var nowUtc = clock.GetUtcNow().UtcDateTime;
                task.RecordDecision(approved, reason, userId, nowUtc);
                record.ResolveApproval(approved);
                await plan.EnqueueEventAsync(record, approved ? FormRuleEvent.Approved : FormRuleEvent.Rejected, nowUtc, token);
                await notices.AddDecisionAsync(record, task, token);
                return (task, record.State);
            }, CommitPolicy.OnSuccess, ct);

            return saved.IsFailure ? saved.Error : new FormApprovalDecisionResponse(saved.Value.Task.Version, saved.Value.State);
        });
}

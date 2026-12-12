using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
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

internal sealed class FormApprovalService(IFormRecordRepository records, IFormApprovalRepository approvals,
    ICurrentUser currentUser, IRequestValidator validator, IUserStatusReader accounts, ILoginMethodRepository accountLocks,
    IMemberRepository members, FormActionRoleGuard roles,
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
                // Cuenta y después miembro, el orden de las bajas y los cambios de rol de Usuarios: una que desactiva a quien
                // decide o le quita el rol espera a esta decisión, o esta lee lo que dejó.
                await accountLocks.LockUserAsync(userId, token);
                var identity = await accounts.LockDeletionStatesAsync([userId], token);
                if (identity.IsFailure) return identity.Error;
                if (identity.Value.Any(status => status.HasDeletionStarted) || await accounts.GetStatusAsync(userId, token) != UserStatus.Active)
                    return Forbidden;
                if (await members.GetByUserIdAsync(userId, token) is not { } member) return Forbidden;
                await members.LockAsync(member.Id, token);

                var record = await records.LockAsync(recordId, token);
                if (record is null || record.DefinitionId != definitionId
                    || await approvals.LockLatestAsync(definitionId, recordId, token) is not { } task)
                    return FormApprovalErrors.NotFound;

                var heldRoles = await roles.ApprovalRolesAsync(userId, token);
                if (heldRoles is null) return Forbidden;
                if (!heldRoles.Contains(task.RoleId)) return FormApprovalErrors.RoleRequired;
                if (!task.SubmitterMayDecide && (record.RespondentUserId == userId || record.CorrectedByUserId == userId))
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
                notices.Add();
                return (task, record.State);
            }, CommitPolicy.OnSuccess, ct);

            return saved.IsFailure ? saved.Error : new FormApprovalDecisionResponse(saved.Value.Task.Version, saved.Value.State);
        });
}

using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>Abre una aprobación dentro de la UoW del motor, con las condiciones de la revisión sellada.</summary>
internal sealed class FormApprovalWriter(IFormApprovalRepository approvals, FormActionRoleGuard roles,
    FormApprovalNoticeIssuer notices, TimeProvider clock) : IFormActionEffect
{
    public FormRuleActionKind Kind => FormRuleActionKind.RequestApproval;

    public Task<IFormPreparedAction> PrepareAsync(FormActionContext context, CancellationToken ct) =>
        Task.FromResult<IFormPreparedAction>(new PreparedApproval(approvals, roles, notices, clock, context.Action, false));

    public Task<IFormPreparedAction> ReconcileAsync(FormActionContext context, CancellationToken ct) =>
        Task.FromResult<IFormPreparedAction>(new PreparedApproval(approvals, roles, notices, clock, context.Action, true));

    private sealed class PreparedApproval(IFormApprovalRepository approvals, FormActionRoleGuard roles, FormApprovalNoticeIssuer notices,
        TimeProvider clock, FormRuleAction action, bool reconcile) : IFormPreparedAction
    {
        public async Task<FormActionOutcome> ApplyAsync(FormRecord record, FormActionExecution execution, CancellationToken ct)
        {
            var roleId = action.RoleId ?? throw new InvalidOperationException("An approval action requires a role.");
            if (reconcile)
            {
                var saved = await approvals.LockLatestAsync(record.DefinitionId, record.Id, ct);
                return saved?.RoleId == roleId ? FormActionOutcome.Done : FormActionOutcome.NotApplicable;
            }

            // El motor ya tiene bloqueada la respuesta: dos reglas o entregas no pueden abrir otra tarea.
            if (record.State != FormRecordState.Received) return FormActionOutcome.NotApplicable;
            var submitterMayDecide = action.SubmitterMayDecide == true;
            var (passedBy, failure) = await roles.CheckApprovalAsync(roleId, record, submitterMayDecide, ct);
            if (failure is not null) return new FormActionOutcome(FormActionExecutionState.Failed, failure);

            var nowUtc = clock.GetUtcNow().UtcDateTime;
            approvals.Add(FormApprovalTask.Create(record.DefinitionId, record.Id, roleId, nowUtc,
                submitterMayDecide, action.RejectReasonRequired != false, passedBy));
            record.RequestApproval();
            notices.Add();
            return FormActionOutcome.Done;
        }
    }
}

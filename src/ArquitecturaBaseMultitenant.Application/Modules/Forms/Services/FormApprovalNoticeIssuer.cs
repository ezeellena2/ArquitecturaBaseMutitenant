using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Notifications;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>Avisa en vivo que cambió lo que espera aprobación y, al decidir, deja la novedad de quien cargó la solicitud.</summary>
internal sealed class FormApprovalNoticeIssuer(ILiveNoticeOutbox notices, INoticeHistoryWriter history, IFormReader forms, ITenantContext tenant)
{
    internal void Add()
    {
        // La señal no identifica un formulario ni una tarea que otro rol no puede ver.
        var tenantId = tenant.RequiredTenantId;
        notices.Add(LiveNoticeAddress.Tenant(tenantId), new LiveNotice(LiveNoticeKind.FormWorkflowNotification, tenantId));
    }

    /// <summary>
    /// Una novedad por decisión, en la misma transacción. No la recibe un cliente, quien ya no está ni quien decidió la propia. Nunca
    /// lleva el motivo ni quién decidió.
    /// </summary>
    internal async Task AddDecisionAsync(FormRecord record, FormApprovalTask task, CancellationToken ct)
    {
        Add();
        if (record is not { RespondentKind: FormRespondentKind.Member, RespondentUserId: { } userId } || userId == task.DecidedByUserId
            || task.DecidedAtUtc is not { } decidedAtUtc || await forms.FindAsync(record.DefinitionId, ct) is not { } form) return;
        await history.AddAsync(new NoticeHistoryItem(
            task.State == FormApprovalState.Approved ? FormDecisionNoticeHistorySource.Approved : FormDecisionNoticeHistorySource.Rejected,
            userId, record.DefinitionId, record.Id, task.Id, decidedAtUtc, form.Name,
            FormRecord.FormatDisplayNumber(form.Prefix, record.Number)), ct);
    }
}

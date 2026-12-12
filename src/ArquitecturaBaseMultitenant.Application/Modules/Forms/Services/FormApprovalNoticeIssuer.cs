using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Notifications;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormApprovalNoticeIssuer(ILiveNoticeOutbox notices, ITenantContext tenant)
{
    internal void Add()
    {
        // La señal no identifica un formulario ni una tarea que otro rol no puede ver.
        var tenantId = tenant.RequiredTenantId;
        notices.Add(LiveNoticeAddress.Tenant(tenantId), new LiveNotice(LiveNoticeKind.FormWorkflowNotification, tenantId));
    }
}

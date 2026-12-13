using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Notifications;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormDocumentNoticeIssuer(ILiveNoticeOutbox notices, ITenantContext tenant)
{
    internal void Add()
    {
        var organization = tenant.RequiredTenantId;
        notices.Add(LiveNoticeAddress.Tenant(organization), new LiveNotice(LiveNoticeKind.FormDocumentChanged, organization));
    }
}

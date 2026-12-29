using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Notifications;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>Encola durante la transacción un aviso por cuenta para el autor de S1 y quienes leen todos los pedidos.</summary>
internal sealed class HelpdeskLiveNoticeIssuer(ILiveNoticeOutbox outbox, IMemberNoticeReader members, ITenantContext tenant)
{
    internal async Task ChangedAsync(HelpdeskRequest request, CancellationToken ct)
    {
        if (tenant.TenantId is not { } tenantId || tenantId == Guid.Empty || request.TenantId != tenantId) return;
        var notice = new LiveNotice(LiveNoticeKind.Helpdesk, request.Id);
        Guid? after = null;
        while (true)
        {
            var recipients = await members.ListLiveNoticeRecipientsAsync(Permissions.Helpdesk.ReadAll, request.AuthorId,
                request.AuthorPeriodId, after, PagedRequest.MaxPageSize, ct);
            foreach (var userId in recipients)
                outbox.Add(LiveNoticeAddress.User(userId), notice);
            if (recipients.Count < PagedRequest.MaxPageSize) return;
            after = recipients[^1];
        }
    }
}

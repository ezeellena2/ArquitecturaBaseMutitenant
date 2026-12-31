using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Notifications;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>Encola una sola señal por cuenta aunque también lea todos los pedidos de la organización.</summary>
internal sealed class HelpdeskLiveNoticeIssuer(ILiveNoticeOutbox outbox, IMemberNoticeReader members, ITenantContext tenant,
    IHelpdeskRequestReader requests)
{
    internal async Task ChangedAsync(HelpdeskRequest request, CancellationToken ct)
    {
        if (tenant.TenantId is not { } tenantId || tenantId == Guid.Empty || request.TenantId != tenantId) return;
        var notice = new LiveNotice(LiveNoticeKind.Helpdesk, request.Id);
        Guid? after = null;
        while (true)
        {
            var readers = await members.ListLiveNoticeRecipientsAsync(Permissions.Helpdesk.ReadAll, request.AuthorId,
                request.AuthorPeriodId, after, PagedRequest.MaxPageSize, ct);
            // Ambas listas usan el mismo cursor. Solo se avanza hasta el último destinatario efectivamente emitido.
            var recipients = readers;
            if (request.Visibility == HelpdeskVisibility.Shared)
            {
                var followers = await requests.ListFollowerIdsAsync(request.Id, after, PagedRequest.MaxPageSize, ct);
                recipients = readers.Union(followers).Order().Take(PagedRequest.MaxPageSize).ToArray();
            }
            foreach (var userId in recipients)
                outbox.Add(LiveNoticeAddress.User(userId), notice);
            if (recipients.Count < PagedRequest.MaxPageSize) return;
            after = recipients[^1];
        }
    }
}

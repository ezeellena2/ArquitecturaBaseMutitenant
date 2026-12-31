using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Notifications;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>Revalida el acceso en la organización abierta antes de exponer el identificador del pedido.</summary>
internal sealed class HelpdeskLiveNoticeGuard(HelpdeskAccessGuard accessGuard, IHelpdeskRequestReader requests)
    : ILiveNoticeTopicGuard
{
    public bool Handles(LiveNoticeKind topic) => topic == LiveNoticeKind.Helpdesk;

    public async Task<bool> IsVisibleAsync(Guid userId, Access access, Guid? tenantId, LiveNoticeDelivery delivery,
        CancellationToken cancellationToken)
    {
        if (access != Access.Business || tenantId is null || tenantId == Guid.Empty || userId == Guid.Empty
            || delivery.Address != LiveNoticeAddress.User(userId) || !Handles(delivery.Notice.Kind)
            || delivery.Notice.Id == Guid.Empty || delivery.Notice.CompanyId is not null) return false;

        var member = await accessGuard.CheckMemberAsync(cancellationToken);
        if (member.IsFailure || member.Value.TenantId != tenantId || member.Value.UserId != userId
            || await requests.FindScopeAsync(delivery.Notice.Id, cancellationToken, member.Value) is not { } request) return false;

        var current = await accessGuard.CheckMemberAsync(cancellationToken);
        if (current.IsFailure || !current.Value.SamePeriod(member.Value)) return false;
        var policy = current.Value.Policy;
        // Poder abrir un enlace compartido no convierte al lector en participante.
        return policy.CanRead(request.Scope, request.Participates)
            && (current.Value.CanReadAll || policy.CanFollow(request.Scope, request.Participates));
    }
}

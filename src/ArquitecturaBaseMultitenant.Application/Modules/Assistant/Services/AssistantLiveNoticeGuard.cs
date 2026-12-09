using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Notifications;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>El buzón de una persona reúne avisos de sus accesos. Cada turno sigue ligado a su acceso y organización.</summary>
internal sealed class AssistantLiveNoticeGuard(IAssistantTurnRepository turns, AssistantConversationPolicy policy)
    : ILiveNoticeTopicGuard
{
    public bool Handles(LiveNoticeKind topic) => topic == LiveNoticeKind.Assistant;

    public async Task<bool> IsVisibleAsync(Guid userId, Access access, Guid? tenantId, LiveNoticeDelivery delivery,
        CancellationToken cancellationToken)
    {
        if (delivery.Address.Audience != LiveNoticeAudience.User)
        {
            return false;
        }

        var work = await turns.GetWorkAsync(delivery.Notice.Id, false, cancellationToken);
        return work is not null && work.OwnerUserId == userId && work.Access == access && work.ScopeTenantId == tenantId
            && (await policy.AuthorizeAsync(cancellationToken)).IsSuccess;
    }
}

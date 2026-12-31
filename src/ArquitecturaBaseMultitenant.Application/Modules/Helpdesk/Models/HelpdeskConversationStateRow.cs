using ArquitecturaBaseMultitenant.Domain.Helpdesk;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

/// <summary>Hechos del pedido actual para calcular los botones y verificar la misma decisión al escribir.</summary>
public sealed record HelpdeskConversationStateRow(HelpdeskRequestScope Scope, HelpdeskRequestType Type, uint Version,
    HelpdeskDeliveryState Delivery, bool Linked, bool Participates, bool HasOutgoing,
    Guid? Resolution, Guid? Confirmed, DateTime? ClosedAtUtc, bool Human = true)
{
    public bool CanDelete(HelpdeskMemberAccess member) =>
        (member.Policy.IsOwn(Scope) || (member.CanDelete && member.Policy.CanRead(Scope)))
        && Scope.Status is HelpdeskRequestStatus.Resolved or HelpdeskRequestStatus.Deleted
        && !HasOutgoing && (Scope.Status == HelpdeskRequestStatus.Deleted || Delivery != HelpdeskDeliveryState.Stopped);

    public bool CanReply(HelpdeskMemberAccess member, bool authorActive) =>
        Delivery != HelpdeskDeliveryState.Stopped && member.Policy.CanReply(Scope, Participates, authorActive);

    public bool CanJoin(HelpdeskMemberAccess member, bool joinWritesEnabled) =>
        joinWritesEnabled && Human && member.CanRequest && member.Policy.CanRead(Scope)
        && !member.Policy.IsOwn(Scope) && !Participates
        && Scope.Visibility == HelpdeskVisibility.Shared && Delivery != HelpdeskDeliveryState.Stopped
        && Scope.Status is HelpdeskRequestStatus.Received or HelpdeskRequestStatus.InProgress;

    public bool CanRefresh => Linked && Scope.Status != HelpdeskRequestStatus.Deleted;

    public HelpdeskRequestDetailResponse Present(HelpdeskRequestDetailResponse detail, HelpdeskMemberAccess member,
        DateTime nowUtc, int days, bool authorActive, bool joinWritesEnabled)
    {
        var until = ClosedAtUtc?.AddDays(days);
        var confirm = Delivery != HelpdeskDeliveryState.Stopped && member.Policy.IsOwn(Scope)
            && Scope.Status == HelpdeskRequestStatus.Resolved && Type == HelpdeskRequestType.Problem
            && Resolution.HasValue && Resolution != Confirmed && nowUtc >= ClosedAtUtc && nowUtc < until;
        return detail with
        {
            Version = Version,
            Resolution = confirm ? Resolution : null,
            ConfirmUntilUtc = confirm ? until : null,
            Can = detail.Can with
            {
                Join = CanJoin(member, joinWritesEnabled),
                Reply = CanReply(member, authorActive),
                Confirm = confirm,
                Delete = CanDelete(member),
                Refresh = CanRefresh,
            },
        };
    }
}

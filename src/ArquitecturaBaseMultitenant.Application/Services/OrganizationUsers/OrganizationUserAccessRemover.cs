using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Legal;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Application.Models.Legal;
using ArquitecturaBaseMultitenant.Domain.Invitations;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Application.Services.OrganizationUsers;

/// <summary>
/// Limpia accesos y membresías de empresa al revocar una invitación huérfana o quitar a alguien, y avisa a los módulos que la
/// membresía terminó (<see cref="IMembershipEndParticipant"/>, precisión 9 de la E16), en la transacción del servicio.
/// </summary>
internal sealed class OrganizationUserAccessRemover(
    IInvitationRepository invitations,
    IMemberRepository members,
    OrganizationUserAssignmentWriter assignments,
    IEnumerable<IMembershipEndParticipant> membershipEnd,
    IDurableIdempotencyWriter idempotency)
{
    /// <summary>
    /// Al revocar, la membresía termina si el miembro queda invitado sin otra invitación pendiente: sin cuenta, se quita; con
    /// cuenta, queda invitado. En los dos casos avisa el fin.
    /// </summary>
    internal async Task<Result> RemoveUnacceptedMemberIfOrphanedAsync(Guid invitationId, Guid memberId,
        CancellationToken cancellationToken)
    {
        var member = await members.GetByIdAsync(memberId, cancellationToken);
        if (member is not { Status: MemberStatus.Invited }) return Result.Success();
        var pendingInvitations = await invitations.ListPendingForMemberAsync(member.Id, cancellationToken);
        if (pendingInvitations.Any(pending => pending.Id != invitationId
            && pending.Status == InvitationStatus.Pending))
            return Result.Success();

        if (member.UserId is null)
        {
            var removed = member.Remove();
            if (removed.IsFailure) return removed;
            members.MarkUpdated(member);
            assignments.Clear(await assignments.GetSnapshotAsync(member.Id, cancellationToken));
        }
        await NotifyEndedAsync(member, cancellationToken);
        return Result.Success();
    }

    internal async Task RemoveMembershipAccessAsync(Guid memberId, OrganizationUserAssignmentSnapshot snapshot,
        DateTime nowUtc, CancellationToken cancellationToken)
    {
        foreach (var pending in await invitations.ListPendingForMemberAsync(memberId, cancellationToken))
            pending.Revoke(nowUtc);
        assignments.Clear(snapshot);
    }

    internal void RecordRemoval(Guid memberId) => idempotency.BindIntegration(IntegrationWriteReceipts.MemberRemoval, memberId);

    /// <summary>Avisa el fin de la membresía a cada módulo, en el alcance de su organización y sin abrir otra UoW.</summary>
    internal async Task NotifyEndedAsync(Member member, CancellationToken cancellationToken)
    {
        var context = new MembershipEndContext(member.TenantId, member.Id);
        foreach (var participant in membershipEnd) await participant.OnEndedAsync(context, cancellationToken);
    }
}

using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Legal;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Application.Models.Legal;
using ArquitecturaBaseMultitenant.Application.Services.Invitations;
using ArquitecturaBaseMultitenant.Domain.Invitations;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Application.Services.OrganizationUsers;

/// <summary>
/// Revoca invitaciones, limpia accesos y membresías de empresa al revocar una huérfana o quitar a alguien, y avisa a los módulos que
/// la membresía terminó (<see cref="IMembershipEndParticipant"/>, precisión 9 de la E16), en la transacción del servicio.
/// </summary>
internal sealed class OrganizationUserAccessRemover(
    IInvitationRepository invitations,
    InvitationExpiryWriter expiries,
    IMemberRepository members,
    OrganizationUserAssignmentWriter assignments,
    IEnumerable<IMembershipEndParticipant> membershipEnd,
    IDurableIdempotencyWriter idempotency)
{
    /// <summary>
    /// Las invitaciones pendientes a esos destinos, que el llamador ya bloqueó, para revocarlas. Toma antes a sus personas, como al
    /// quitarlas: revocar una recién vencida toma la fila antes que el bloqueo de los datos de la persona, y al revés se cruzarían
    /// (40P01). Las lee con esos bloqueos ya tomados, así ve lo que confirmó quien los tenía.
    /// </summary>
    internal async Task<IReadOnlyList<Invitation>> LockPendingAsync(IReadOnlyCollection<InvitationIdentity> destinations,
        CancellationToken cancellationToken)
    {
        foreach (var memberId in (await invitations.ListPendingMemberIdsAsync(destinations, cancellationToken)).Order())
            await members.LockAsync(memberId, cancellationToken);
        return await invitations.ListPendingByDestinationsAsync(destinations, cancellationToken);
    }

    /// <summary>
    /// Revoca esas invitaciones. La que ya había vencido deja antes su vencimiento en la auditoría, con las empresas que la persona
    /// todavía tiene: todo el que cierra una invitación pasa por acá antes de tocarle los accesos.
    /// </summary>
    internal async Task<Result> RevokeAsync(IReadOnlyCollection<Invitation> pending, DateTime nowUtc,
        CancellationToken cancellationToken)
    {
        await expiries.RecordAsync(pending, nowUtc, cancellationToken);
        foreach (var invitation in pending)
        {
            var revoked = invitation.Revoke(nowUtc);
            if (revoked.IsFailure) return revoked;
        }

        return Result.Success();
    }

    /// <summary>
    /// Al revocar o purgar, la membresía termina si el miembro queda invitado sin otra invitación pendiente: sin cuenta, se quita;
    /// con cuenta, queda invitado. En los dos casos pierde sus roles y sus empresas, porque ya no figura en ninguna lista desde donde
    /// quitárselos, y se avisa el fin. <paramref name="reason"/> lo trae la baja de la cuenta: revocar o purgar no es una baja.
    /// </summary>
    internal async Task<Result> RemoveUnacceptedMemberIfOrphanedAsync(Guid invitationId, Guid memberId,
        CancellationToken cancellationToken, MemberRemovalReason? reason = null)
    {
        var member = await members.GetByIdAsync(memberId, cancellationToken);
        if (member is not { Status: MemberStatus.Invited }) return Result.Success();
        var pendingInvitations = await invitations.ListPendingForMemberAsync(member.Id, cancellationToken);
        if (pendingInvitations.Any(pending => pending.Id != invitationId
            && pending.Status == InvitationStatus.Pending))
            return Result.Success();

        var periodId = member.PeriodId;
        if (member.UserId is null)
        {
            var removed = member.Remove(reason);
            if (removed.IsFailure) return removed;
        }
        // Con cuenta cambia solo la versión: una ficha que quedó abierta choca al guardar, en vez de devolverle los roles.
        members.MarkUpdated(member);
        assignments.Clear(await assignments.GetSnapshotAsync(member.Id, cancellationToken));
        await NotifyEndedAsync(member, periodId, cancellationToken);
        return Result.Success();
    }

    internal async Task RemoveMembershipAccessAsync(Guid memberId, OrganizationUserAssignmentSnapshot snapshot,
        DateTime nowUtc, CancellationToken cancellationToken)
    {
        await RevokeAsync(await invitations.ListPendingForMemberAsync(memberId, cancellationToken), nowUtc, cancellationToken);
        assignments.Clear(snapshot);
    }

    internal void RecordRemoval(Guid memberId) => idempotency.BindIntegration(IntegrationWriteReceipts.MemberRemoval, memberId);

    /// <summary>Avisa el fin de la membresía a cada módulo, en el alcance de su organización y sin abrir otra UoW.</summary>
    internal async Task NotifyEndedAsync(Member member, Guid? periodId, CancellationToken cancellationToken)
    {
        // Revocar una invitación con cuenta no desvincula a un usuario activo ni toma el bloqueo de su cuenta.
        var departingUserId = member.Status == MemberStatus.Invited ? null : member.UserId;
        var context = new MembershipEndContext(member.TenantId, member.Id, periodId, departingUserId, member.RemovalReason);
        foreach (var participant in membershipEnd) await participant.OnEndedAsync(context, cancellationToken);
    }
}

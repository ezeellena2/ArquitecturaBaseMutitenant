using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Common.Text;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Retention;
using ArquitecturaBaseMultitenant.Application.Services.OrganizationUsers;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Application.Services.Invitations;

/// <summary>
/// Purga una invitación que venció sin aceptarse (ADR 0062), dentro de la transacción del servicio, y hace lo mismo que revocarla:
/// la persona pierde sus roles y sus empresas y, sin cuenta, sale de la organización, y se avisa el fin de su membresía. Toma los
/// locks de revocar, en su orden, y la borra solo si sigue vencida y sin aceptar: si mientras esperaba la revocaron o la reenviaron,
/// no toca nada. El miembro se queda con su contacto enmascarado, para que la auditoría siga nombrando a la persona.
/// </summary>
internal sealed class ExpiredInvitationRemover(
    IInvitationRetentionRepository retention,
    InvitationIssuingGuard destinations,
    IInvitationRepository invitations,
    IMemberRepository members,
    OrganizationUserAccessRemover accesses)
{
    internal async Task<Result<RetentionBatch>> RemoveNextAsync(DateTime expiredBeforeUtc, RetentionCursor? after,
        CancellationToken ct)
    {
        if (await retention.FindExpiredAsync(expiredBeforeUtc, after, ct) is not { } expired) return new RetentionBatch(0, null);
        var next = new RetentionCursor(expired.ExpiresAtUtc, expired.Id);
        await destinations.LockDestinationAsync(expired.Destination, ct);
        await invitations.LockAsync(expired.Id, ct);
        if (!await retention.DeleteExpiredAsync(expired.Id, expiredBeforeUtc, ct)) return new RetentionBatch(0, next);
        var member = await members.GetByIdAsync(expired.MemberId, ct)
            ?? throw Invariant.Broken("An invitation belongs to a member of its organization.");
        // Quien ya entró por otra invitación tiene su nombre o la que aceptó, que se conserva.
        if (member.Status == MemberStatus.Invited) member.KeepInvitedContact(PersonalDataMask.Invitation(expired.Destination));
        var ended = await accesses.RemoveUnacceptedMemberIfOrphanedAsync(expired.Id, expired.MemberId, ct);
        return ended.IsFailure ? ended.Error : new RetentionBatch(1, next);
    }
}

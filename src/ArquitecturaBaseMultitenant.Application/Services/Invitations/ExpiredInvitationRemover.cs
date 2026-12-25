using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Common.Text;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Legal;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Invitations;
using ArquitecturaBaseMultitenant.Application.Models.Retention;
using ArquitecturaBaseMultitenant.Application.Services.OrganizationUsers;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Application.Services.Invitations;

/// <summary>
/// Elige y purga las invitaciones que vencieron sin aceptarse (ADR 0062). Purgar una, dentro de la transacción del servicio, hace lo
/// mismo que revocarla: la persona pierde sus roles y sus empresas y, sin cuenta, sale de la organización, y se avisa el fin de su
/// membresía. A quien un módulo pide conservar (<see cref="IMembershipRetentionParticipant"/>) no le pasa nada, y su invitación queda
/// hasta que alguien la resuelva. El miembro que sale se queda con su contacto enmascarado, para que la auditoría lo siga nombrando.
/// </summary>
internal sealed class ExpiredInvitationRemover(
    IInvitationRetentionRepository retention,
    InvitationIssuingGuard destinations,
    IInvitationRepository invitations,
    IMemberRepository members,
    IEnumerable<IMembershipRetentionParticipant> participants,
    OrganizationUserAccessRemover accesses)
{
    /// <summary>Cuántas mira cada consulta: a cada módulo se le pregunta una vez por página, no una vez por persona.</summary>
    internal const int PageSize = 100;

    /// <summary>
    /// La página que sigue, sin bloqueos y sin las de quien hay que conservar. Puede venir vacía y no ser la última: el cursor pasa
    /// también por las que se conservan, que vencieron antes y quedarían siempre adelante.
    /// </summary>
    internal async Task<ExpiredInvitationPage> ListAsync(DateTime expiredBeforeUtc, RetentionCursor? after, CancellationToken ct)
    {
        var page = await retention.ListExpiredAsync(expiredBeforeUtc, after, PageSize, ct);
        var next = page.Count < PageSize ? null : new RetentionCursor(page[^1].ExpiresAtUtc, page[^1].Id);
        // A quien ya entró por otra invitación, borrarle esta no lo saca.
        Guid[] leaving = [.. page.Where(row => row.MemberInvited).Select(row => row.MemberId).Distinct()];
        if (leaving.Length == 0) return new ExpiredInvitationPage(page, next);
        var retained = new HashSet<Guid>();
        foreach (var participant in participants) retained.UnionWith(await participant.ListRetainedAsync(leaving, ct));
        return new ExpiredInvitationPage([.. page.Where(row => !retained.Contains(row.MemberId))], next);
    }

    /// <summary>
    /// Toma los bloqueos de revocar (el destino y la invitación), después los de quitar a la persona (el miembro y el de cada módulo) y
    /// recién ahí borra la fila. Quien la está quitando toca esa fila al final, con los suyos ya tomados: al revés se cruzarían (40P01).
    /// Falso, sin tocar nada, si mientras esperaba la revocaron, la reenviaron o un módulo le guardó datos.
    /// </summary>
    internal async Task<Result<bool>> RemoveAsync(ExpiredInvitationRow expired, DateTime expiredBeforeUtc, CancellationToken ct)
    {
        await destinations.LockDestinationAsync(expired.Destination, ct);
        await invitations.LockAsync(expired.Id, ct);
        await members.LockAsync(expired.MemberId, ct);
        var retained = false;
        foreach (var participant in participants) retained |= await participant.LockAndCheckRetainedAsync(expired.MemberId, ct);

        var member = await members.GetByIdAsync(expired.MemberId, ct)
            ?? throw Invariant.Broken("An invitation belongs to a member of its organization.");
        if (retained && member.Status == MemberStatus.Invited) return false;
        if (!await retention.DeleteExpiredAsync(expired.Id, expiredBeforeUtc, ct)) return false;
        // Quien ya entró por otra invitación tiene su nombre o la que aceptó, que se conserva.
        if (member.Status == MemberStatus.Invited) member.KeepInvitedContact(PersonalDataMask.Invitation(expired.Destination));
        var ended = await accesses.RemoveUnacceptedMemberIfOrphanedAsync(expired.Id, expired.MemberId, ct);
        return ended.IsFailure ? ended.Error : true;
    }
}

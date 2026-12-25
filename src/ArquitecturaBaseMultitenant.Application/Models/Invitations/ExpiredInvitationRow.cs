using ArquitecturaBaseMultitenant.Application.Models.Retention;
using ArquitecturaBaseMultitenant.Domain.Invitations;

namespace ArquitecturaBaseMultitenant.Application.Models.Invitations;

/// <summary>
/// Una invitación que venció sin aceptarse y ya se puede purgar: lo que hace falta para tomar sus locks y cerrar su membresía.
/// <paramref name="MemberInvited"/> dice si la persona todavía no entró: solo a ella purgarla la saca de la organización.
/// </summary>
public sealed record ExpiredInvitationRow(Guid Id, Guid MemberId, InvitationIdentity Destination, DateTime ExpiresAtUtc, bool MemberInvited)
{
    public override string ToString() => $"ExpiredInvitationRow {{ Id = {Id} }}";
}

/// <summary>Una página de invitaciones para purgar y desde dónde sigue la próxima, o null si ya no quedan. Vacía no es la última.</summary>
public sealed record ExpiredInvitationPage(IReadOnlyList<ExpiredInvitationRow> Items, RetentionCursor? Next);

using ArquitecturaBaseMultitenant.Domain.Invitations;

namespace ArquitecturaBaseMultitenant.Application.Models.Invitations;

/// <summary>Una invitación que venció sin aceptarse y ya se puede purgar: lo que hace falta para tomar sus locks y cerrar su membresía.</summary>
public sealed record ExpiredInvitationRow(Guid Id, Guid MemberId, InvitationIdentity Destination, DateTime ExpiresAtUtc)
{
    public override string ToString() => $"ExpiredInvitationRow {{ Id = {Id} }}";
}

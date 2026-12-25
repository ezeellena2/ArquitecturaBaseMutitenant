using ArquitecturaBaseMultitenant.Domain.Invitations;

namespace ArquitecturaBaseMultitenant.Application.Models.Invitations;

/// <summary>A dónde y a quién va una invitación: lo que hace falta para tomar sus bloqueos antes de leerla. No cambia mientras existe.</summary>
public sealed record InvitationTargetRow(InvitationIdentity Destination, Guid MemberId)
{
    public override string ToString() => $"InvitationTargetRow {{ MemberId = {MemberId} }}";
}

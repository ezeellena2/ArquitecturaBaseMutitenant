using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Application.Models.Tenancy;

/// <summary>Estado de una membresía citada en un mensaje del Asistente (invitación sin cuenta o vínculo a cuenta).</summary>
public sealed record MemberSubjectStateRow(Guid MemberId, MemberStatus Status, Guid? UserId, MemberRemovalReason? RemovalReason)
{
    /// <summary>Una invitación que terminó sin que la acepten: se canceló, se quitó a la persona o venció y se purgó. No es una baja.</summary>
    public bool IsEndedInvitation => UserId is null && Status == MemberStatus.Removed && !IsAccountDeletion;

    private bool IsAccountDeletion => RemovalReason == MemberRemovalReason.AccountDeleted;

    /// <summary>
    /// Si la persona se dio de baja. De quien tiene cuenta lo dice <paramref name="deletionStarted"/>; de quien no la tiene, el motivo con
    /// que salió: es la invitación pendiente que cerró una baja.
    /// </summary>
    public bool IsDeleted(Func<Guid, bool> deletionStarted)
    {
        ArgumentNullException.ThrowIfNull(deletionStarted);
        return UserId is { } userId ? deletionStarted(userId) : IsAccountDeletion;
    }
}

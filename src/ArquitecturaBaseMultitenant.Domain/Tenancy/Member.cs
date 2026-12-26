using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.Tenancy;

/// <summary>Vincula una identidad global con un espacio privado y conserva su estado y fecha de incorporación.</summary>
public sealed class Member : Entity, ITenantOwned, IAuditable, IVersioned
{
    private Member()
    {
    }

    private Member(Guid userId)
    {
        if (userId == Guid.Empty)
        {
            throw new ArgumentException("The user id cannot be empty.", nameof(userId));
        }

        UserId = userId;
        Status = MemberStatus.Invited;
    }

    public Guid TenantId { get; private set; }

    public Guid? UserId { get; private set; }

    public MemberStatus Status { get; private set; }
    public MemberRemovalReason? RemovalReason { get; private set; }

    /// <summary>Identifica la pertenencia actual sin conceder permisos ni exponerla en la auditoría.</summary>
    [NotAudited]
    public Guid? PeriodId { get; private set; }

    public DateTime? JoinedAtUtc { get; private set; }

    /// <summary>
    /// El correo o el teléfono, enmascarado, de la última invitación suya que se purgó (ADR 0062): con él la auditoría sigue
    /// nombrando a quien no tiene nombre. Es técnico, no se audita.
    /// </summary>
    [NotAudited]
    public string? InvitedContact { get; private set; }

    public uint Version { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedBy { get; private set; }
    public DateTime? ModifiedAtUtc { get; private set; }
    public Guid? ModifiedBy { get; private set; }

    public static Member Invite(Guid userId) => new(userId);

    public static Member Invite() => new() { Status = MemberStatus.Invited };

    public Result AssignUser(Guid userId)
    {
        if (userId == Guid.Empty) throw new ArgumentException("The user id cannot be empty.", nameof(userId));
        if (Status != MemberStatus.Invited || UserId is not null) return MemberErrors.InvalidTransition;
        UserId = userId;
        return Result.Success();
    }

    public Result Activate(DateTime joinedAtUtc)
    {
        if (joinedAtUtc.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException("The join instant must be UTC.", nameof(joinedAtUtc));
        }

        if (Status is not (MemberStatus.Invited or MemberStatus.Inactive))
        {
            return MemberErrors.InvalidTransition;
        }

        if (UserId is null) return MemberErrors.IdentityRequired;

        // Una versión anterior pudo quitarlo y volverlo a invitar sin vaciar el período.
        if (Status == MemberStatus.Invited || PeriodId is null) PeriodId = Guid.CreateVersion7();
        JoinedAtUtc ??= joinedAtUtc;
        Status = MemberStatus.Active;
        return Result.Success();
    }

    public Result Deactivate()
    {
        if (Status != MemberStatus.Active)
        {
            return MemberErrors.InvalidTransition;
        }

        Status = MemberStatus.Inactive;
        return Result.Success();
    }

    public Result PrepareForInvitation()
    {
        if (Status == MemberStatus.Invited) return Result.Success();
        if (Status != MemberStatus.Removed) return MemberErrors.InvalidTransition;
        PeriodId = null;
        Status = MemberStatus.Invited;
        RemovalReason = null;
        return Result.Success();
    }

    public Result Remove(MemberRemovalReason? reason = null)
    {
        if (Status == MemberStatus.Removed)
        {
            return MemberErrors.InvalidTransition;
        }

        PeriodId = null;
        Status = MemberStatus.Removed;
        RemovalReason = reason;
        // A quien tiene cuenta la nombra su cuenta: así, al borrarla, no queda nada de su contacto.
        if (UserId is not null) InvitedContact = null;
        return Result.Success();
    }

    /// <summary>Guarda el contacto, ya enmascarado, de la invitación que se está purgando.</summary>
    public void KeepInvitedContact(string maskedContact)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(maskedContact);
        InvitedContact = maskedContact;
    }
}

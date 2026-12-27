using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Domain.UnitTests.Tenancy;

/// <summary>
/// Comprueba las transiciones de una membresía y rechaza cambios inválidos. Mantiene el sellado del espacio
/// a cargo del interceptor.
/// </summary>
public sealed class MemberTests
{
    [Fact]
    public void An_unbound_invitee_cannot_activate_and_can_only_bind_once()
    {
        var member = Member.Invite();
        var userId = Guid.CreateVersion7();
        var joinedAtUtc = new DateTime(2026, 10, 1, 12, 0, 0, DateTimeKind.Utc);

        Assert.Null(member.UserId);
        Assert.Equal(MemberErrors.IdentityRequired, member.Activate(joinedAtUtc).Error);
        Assert.Equal(MemberStatus.Invited, member.Status);
        Assert.True(member.AssignUser(userId).IsSuccess);
        Assert.Equal(MemberErrors.InvalidTransition, member.AssignUser(Guid.CreateVersion7()).Error);
        Assert.Equal(userId, member.UserId);
        Assert.True(member.Activate(joinedAtUtc).IsSuccess);
    }

    [Fact]
    public void A_removed_invitee_cannot_be_bound()
    {
        var member = Member.Invite();

        Assert.True(member.Remove().IsSuccess);
        Assert.Equal(MemberErrors.InvalidTransition, member.AssignUser(Guid.CreateVersion7()).Error);
    }

    [Fact]
    public void Member_moves_from_invited_through_active_and_inactive_to_removed()
    {
        var member = Member.Invite(Guid.CreateVersion7());
        var joinedAtUtc = new DateTime(2026, 9, 28, 12, 0, 0, DateTimeKind.Utc);

        Assert.Equal(MemberStatus.Invited, member.Status);
        Assert.True(member.Activate(joinedAtUtc).IsSuccess);
        Assert.Equal(MemberStatus.Active, member.Status);
        Assert.Equal(joinedAtUtc, member.JoinedAtUtc);
        Assert.True(member.Deactivate().IsSuccess);
        Assert.Equal(MemberStatus.Inactive, member.Status);
        Assert.True(member.Activate(joinedAtUtc.AddDays(1)).IsSuccess);
        Assert.Equal(joinedAtUtc, member.JoinedAtUtc);
        Assert.True(member.Remove().IsSuccess);
        Assert.Equal(MemberStatus.Removed, member.Status);
        Assert.Equal(MemberErrors.InvalidTransition, member.Activate(joinedAtUtc.AddDays(2)).Error);
    }

    [Fact]
    public void Only_leaving_ends_the_period_and_rejoining_preserves_the_first_join_date()
    {
        var member = Member.Invite(Guid.CreateVersion7());
        var first = new DateTime(2026, 9, 28, 12, 0, 0, DateTimeKind.Utc);
        Assert.Null(member.PeriodId);
        Assert.True(member.Activate(first).IsSuccess);
        var period = Assert.IsType<Guid>(member.PeriodId);
        Assert.NotEqual(Guid.Empty, period);
        Assert.True(member.Deactivate().IsSuccess);
        Assert.Equal(period, member.PeriodId);
        Assert.True(member.Activate(first.AddDays(1)).IsSuccess);
        Assert.Equal(period, member.PeriodId);

        Assert.True(member.Remove().IsSuccess);
        Assert.Null(member.PeriodId);
        Assert.True(member.PrepareForInvitation().IsSuccess);
        Assert.Null(member.PeriodId);
        Assert.True(member.Activate(first.AddDays(2)).IsSuccess);
        Assert.NotEqual(period, Assert.IsType<Guid>(member.PeriodId));
        Assert.Equal(first, member.JoinedAtUtc);
    }

    [Fact]
    public void Member_rejects_invalid_transitions()
    {
        var member = Member.Invite(Guid.CreateVersion7());

        Assert.Equal(MemberErrors.InvalidTransition, member.Deactivate().Error);
        Assert.True(member.Remove().IsSuccess);
        Assert.Equal(MemberErrors.InvalidTransition, member.Remove().Error);
    }

    [Fact]
    public void A_removed_member_can_be_invited_again_without_erasing_the_previous_join_date()
    {
        var member = Member.Invite(Guid.CreateVersion7());
        var joinedAtUtc = new DateTime(2026, 9, 28, 12, 0, 0, DateTimeKind.Utc);
        Assert.True(member.Activate(joinedAtUtc).IsSuccess);
        Assert.True(member.Remove().IsSuccess);

        Assert.True(member.PrepareForInvitation().IsSuccess);
        Assert.Equal(MemberStatus.Invited, member.Status);
        Assert.Null(member.RemovalReason);
        Assert.Equal(joinedAtUtc, member.JoinedAtUtc);
        var activeMember = Member.Invite(Guid.CreateVersion7());
        Assert.True(activeMember.Activate(joinedAtUtc).IsSuccess);
        Assert.True(activeMember.PrepareForInvitation().IsFailure);
    }

    // ADR 0062: el contacto enmascarado de una invitación purgada nombra en la auditoría a quien no tiene cuenta. A quien tiene, la
    // nombra su cuenta, y al salir o borrarla no queda nada de su contacto.
    [Theory]
    [InlineData(false, null, "ca•••@example.test")]
    [InlineData(true, null, null)]
    [InlineData(true, MemberRemovalReason.AccountDeleted, null)]
    public void A_removed_member_keeps_its_masked_contact_only_without_an_account(bool hasAccount, MemberRemovalReason? reason,
        string? expected)
    {
        var member = hasAccount ? Member.Invite(Guid.CreateVersion7()) : Member.Invite();
        Assert.Null(member.InvitedContact);
        Assert.Throws<ArgumentException>(() => member.KeepInvitedContact(" "));
        member.KeepInvitedContact("ca•••@example.test");
        Assert.Equal("ca•••@example.test", member.InvitedContact);

        Assert.True(member.Remove(reason).IsSuccess);

        Assert.Equal(expected, member.InvitedContact);
    }

    [Fact]
    public void Member_has_no_ownership_flag()
    {
        Assert.Null(typeof(Member).GetProperty("IsOwner"));
        Assert.True(typeof(ITenantOwned).IsAssignableFrom(typeof(Member)));
    }

    [Fact]
    public void Member_is_audited_and_uses_a_database_version_for_concurrent_edits()
    {
        var member = Member.Invite(Guid.CreateVersion7());

        Assert.IsAssignableFrom<IAuditable>(member);
        Assert.IsAssignableFrom<IVersioned>(member);
        Assert.Equal(default, member.CreatedAtUtc);
        Assert.Null(member.ModifiedAtUtc);
    }

    [Fact]
    public void Tenant_column_starts_unset_for_the_interceptor_to_stamp()
    {
        var member = Member.Invite(Guid.CreateVersion7());

        Assert.Equal(Guid.Empty, member.TenantId);
    }
}

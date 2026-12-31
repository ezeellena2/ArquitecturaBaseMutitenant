using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Domain.UnitTests.Helpdesk;

/// <summary>SP-02 a SP-04 y H8. Poder consultar un pedido no da autoría sobre él.</summary>
public sealed class HelpdeskAccessPolicyTests
{
    private readonly Guid tenant = Guid.CreateVersion7();
    private readonly Guid author = Guid.CreateVersion7();
    private readonly Guid period = Guid.CreateVersion7();

    private HelpdeskRequestScope Private => new(tenant, author, period, HelpdeskVisibility.Private, HelpdeskRequestStatus.Received);
    private HelpdeskRequestScope Shared => Private with { Visibility = HelpdeskVisibility.Shared };

    [Theory]
    [InlineData(HelpdeskRequestStatus.Received, true)]
    [InlineData(HelpdeskRequestStatus.InProgress, true)]
    [InlineData(HelpdeskRequestStatus.Resolved, false)]
    [InlineData(HelpdeskRequestStatus.Deleted, false)]
    public void Only_open_shared_requests_allow_a_coworker_to_read(HelpdeskRequestStatus status, bool open)
    {
        var owner = Person(author, period);
        var colleague = Person(Guid.CreateVersion7(), Guid.CreateVersion7());
        foreach (var request in new[] { Private, Shared })
        {
            var current = request with { Status = status };
            Assert.True(owner.IsOwn(current));
            Assert.True(owner.CanRead(current));
            Assert.False(colleague.IsOwn(current));
            Assert.Equal(open && request.Visibility == HelpdeskVisibility.Shared, colleague.CanRead(current));
            Assert.True(Person(Guid.CreateVersion7(), Guid.CreateVersion7(), all: true).CanRead(current));
        }
    }

    [Fact]
    public void Rejoining_with_the_same_account_never_restores_authorship()
    {
        var person = Member.Invite(author);
        var joined = new DateTime(2026, 12, 28, 10, 0, 0, DateTimeKind.Utc);
        Assert.True(person.Activate(joined).IsSuccess);
        var old = Private with { AuthorPeriodId = person.PeriodId };
        HelpdeskAccessPolicy Now(bool all = false) => HelpdeskAccessPolicy.ForMember(tenant, author, person.PeriodId,
            person.Status, UserStatus.Active, canRequest: true, canReadAll: all);

        Assert.True(Now().CanRead(old));
        Assert.True(person.Deactivate().IsSuccess);
        Assert.False(Now(all: true).CanRead(old));
        Assert.True(person.Activate(joined.AddDays(1)).IsSuccess);
        Assert.True(Now().IsOwn(old));
        Assert.True(person.Remove().IsSuccess);
        Assert.True(person.PrepareForInvitation().IsSuccess);
        Assert.True(person.Activate(joined.AddDays(2)).IsSuccess);
        Assert.False(Now().IsOwn(old));
        Assert.False(Now().CanRead(old));
        Assert.True(Now().CanRead(old with { Visibility = HelpdeskVisibility.Shared }));
        Assert.True(Now(all: true).CanRead(old));
        Assert.False(Now(all: true).IsOwn(old));
    }

    [Fact]
    public void Losing_read_all_hides_a_private_request_even_with_the_same_period_identifier()
    {
        var viewer = Guid.CreateVersion7();
        Assert.True(Person(viewer, period, all: true).CanRead(Private));
        Assert.False(Person(viewer, period).CanRead(Private));
        Assert.False(Person(viewer, period).IsOwn(Private));
        Assert.False(Person(author, period, request: false).CanRead(Shared));
        Assert.False(Person(author, period, request: false, all: true).IsOwn(Private));
    }

    [Fact]
    public void Read_all_never_crosses_organizations_or_depends_on_the_author_still_being_present()
    {
        var all = Person(author, period, all: true);
        var foreign = Shared with { TenantId = Guid.CreateVersion7() };
        Assert.False(all.CanRead(foreign));
        Assert.False(all.IsOwn(foreign));
        var anonymous = Private with { AuthorId = null, AuthorPeriodId = null };
        Assert.True(all.CanRead(anonymous));
        Assert.False(all.IsOwn(anonymous));
        Assert.False(Person(author, period).CanRead(anonymous));
    }

    [Theory]
    [InlineData(MemberStatus.Invited, UserStatus.Active)]
    [InlineData(MemberStatus.Removed, UserStatus.Active)]
    [InlineData(MemberStatus.Inactive, UserStatus.Active)]
    [InlineData(MemberStatus.Active, UserStatus.Suspended)]
    [InlineData(MemberStatus.Active, UserStatus.PendingDeletion)]
    [InlineData(MemberStatus.Active, UserStatus.Deleted)]
    public void Inactive_identities_have_no_access_even_with_previous_grants(MemberStatus status, UserStatus account)
    {
        var viewer = HelpdeskAccessPolicy.ForMember(tenant, author, period, status, account, true, true);
        Assert.False(viewer.IsOwn(Private));
        Assert.False(viewer.CanRead(Shared));
    }

    [Fact]
    public void Missing_identity_or_period_cannot_match_an_empty_request()
    {
        foreach (var absent in new Guid?[] { null, Guid.Empty })
        {
            var viewer = Person(author, absent, all: true);
            Assert.False(viewer.IsOwn(Private with { AuthorPeriodId = absent }));
            Assert.False(viewer.CanRead(Shared));
        }
        Assert.False(Person(Guid.Empty, period, all: true).CanRead(Shared));
        var empty = HelpdeskAccessPolicy.ForMember(Guid.Empty, author, period, MemberStatus.Active, UserStatus.Active, true, true);
        Assert.False(empty.CanRead(Private with { TenantId = Guid.Empty }));
    }

    [Fact]
    public void A_credential_needs_read_all_even_for_its_own_shared_request()
    {
        var fromIntegration = Shared with { AuthorId = null, AuthorPeriodId = null };
        var writer = HelpdeskAccessPolicy.ForIntegration(tenant, author, isActive: true, canReadAll: false);
        Assert.False(writer.CanRead(fromIntegration));
        Assert.False(writer.CanRead(Shared));
        var reader = HelpdeskAccessPolicy.ForIntegration(tenant, author, isActive: true, canReadAll: true);
        Assert.True(reader.CanRead(fromIntegration));
        Assert.True(reader.CanRead(Private));
        Assert.False(reader.IsOwn(Private));
        Assert.False(reader.CanRead(Private with { TenantId = Guid.CreateVersion7() }));
        Assert.False(HelpdeskAccessPolicy.ForIntegration(tenant, Guid.Empty, true, true).CanRead(Shared));
        Assert.False(HelpdeskAccessPolicy.ForIntegration(tenant, author, isActive: false, canReadAll: true).CanRead(Shared));
    }

    [Fact]
    public void Reply_requires_participation_or_read_all_when_the_original_author_is_gone()
    {
        var reader = Person(Guid.CreateVersion7(), Guid.CreateVersion7(), all: true);
        var coworker = Person(Guid.CreateVersion7(), Guid.CreateVersion7());
        Assert.True(Person(author, period).CanReply(Private, false, true));
        Assert.True(coworker.CanReply(Shared, true, true));
        Assert.False(coworker.CanReply(Private, true, true));
        Assert.False(reader.CanReply(Private, false, true));
        Assert.True(reader.CanReply(Private, false, false));
        Assert.False(coworker.CanReply(Shared, false, false));
        Assert.False(HelpdeskAccessPolicy.ForIntegration(tenant, author, true, true).CanReply(Shared, false, false));
        Assert.False(reader.CanReply(Private with { Status = HelpdeskRequestStatus.Deleted }, true, false));
        Assert.False(reader.CanReply(Shared with { TenantId = Guid.CreateVersion7() }, true, false));
    }

    [Fact]
    public void A_current_follower_can_answer_a_resolved_shared_request_without_becoming_its_author()
    {
        var follower = Person(Guid.CreateVersion7(), Guid.CreateVersion7());
        var closed = Shared with { Status = HelpdeskRequestStatus.Resolved };

        Assert.True(follower.CanReply(closed, participates: true, authorActive: true));
        Assert.False(follower.IsOwn(closed));
        Assert.False(follower.CanReply(closed, participates: false, authorActive: true));
        Assert.False(follower.CanReply(Private, participates: true, authorActive: true));
        Assert.False(follower.CanReply(closed with { TenantId = Guid.CreateVersion7() }, true, true));
        Assert.False(follower.CanReply(closed with { Status = HelpdeskRequestStatus.Deleted }, true, true));
        Assert.False(Person(author, period, request: false).CanReply(closed, true, true));
    }

    [Fact]
    public void Delete_includes_read_all_but_read_all_does_not_imply_delete()
    {
        Assert.Contains(Permissions.Helpdesk.ReadAll, Permissions.Inclusions.Effective([Permissions.Helpdesk.Delete]));
        Assert.DoesNotContain(Permissions.Helpdesk.Delete, Permissions.Inclusions.Effective([Permissions.Helpdesk.ReadAll]));
    }

    private HelpdeskAccessPolicy Person(Guid userId, Guid? periodId, bool request = true, bool all = false) =>
        HelpdeskAccessPolicy.ForMember(tenant, userId, periodId, MemberStatus.Active, UserStatus.Active, request, all);
}

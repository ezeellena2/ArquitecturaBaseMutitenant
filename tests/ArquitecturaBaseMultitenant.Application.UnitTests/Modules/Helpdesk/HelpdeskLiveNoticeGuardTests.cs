using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Helpdesk;

/// <summary>SP-07 y X4. Una conexión que sigue abierta no conserva la autorización original.</summary>
public sealed class HelpdeskLiveNoticeGuardTests
{
    private readonly HelpdeskAccessFixture member = new();
    private readonly Guid id = Guid.CreateVersion7();
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private LiveNoticeDelivery Delivery => new(LiveNoticeAddress.User(member.UserId), new(LiveNoticeKind.Helpdesk, id));
    private HelpdeskRequestScope Own => new(member.TenantId, member.UserId, member.PeriodId,
        HelpdeskVisibility.Private, HelpdeskRequestStatus.InProgress);

    [Fact]
    public async Task Neither_the_account_channel_nor_a_public_link_grants_access_to_a_request()
    {
        var other = Own with { AuthorId = Guid.CreateVersion7() };
        Assert.False(await VisibleAsync(Guard(other)));
        Assert.False(await VisibleAsync(Guard(other with { Visibility = HelpdeskVisibility.Shared })));
        Assert.False(await VisibleAsync(Guard(null)));
        member.Granted = [Permissions.Helpdesk.ReadAll];
        Assert.True(await VisibleAsync(Guard(other)));
        Assert.False(await VisibleAsync(Guard(other with { TenantId = Guid.CreateVersion7() })));
        var revoked = Guard(other, () => member.Granted = [Permissions.Helpdesk.Request]);
        Assert.False(await VisibleAsync(revoked));
    }

    [Fact]
    public async Task Only_the_original_period_survives_and_only_while_the_account_and_module_are_active()
    {
        var guard = Guard(Own);
        Assert.True(guard.Handles(LiveNoticeKind.Helpdesk));
        Assert.False(guard.Handles(LiveNoticeKind.Account));
        Assert.True(await VisibleAsync(guard));
        member.Enabled = false;
        Assert.False(await VisibleAsync(guard));
        member.Enabled = true;
        member.Account = UserStatus.Suspended;
        Assert.False(await VisibleAsync(guard));
        member.Account = UserStatus.Active;
        member.Membership = MemberStatus.Inactive;
        Assert.False(await VisibleAsync(guard));
        member.Membership = MemberStatus.Active;
        Assert.True(await VisibleAsync(guard));
        member.PeriodId = Guid.CreateVersion7();
        Assert.False(await VisibleAsync(guard));
    }

    [Fact]
    public async Task No_other_access_organization_or_address_receives_the_identifier()
    {
        var guard = Guard(Own);
        Assert.False(await guard.IsVisibleAsync(member.UserId, Access.Consumer, member.TenantId, Delivery, Ct));
        Assert.False(await guard.IsVisibleAsync(member.UserId, Access.Platform, null, Delivery, Ct));
        Assert.False(await guard.IsVisibleAsync(member.UserId, Access.Business, Guid.CreateVersion7(), Delivery, Ct));
        Assert.False(await guard.IsVisibleAsync(Guid.CreateVersion7(), Access.Business, member.TenantId, Delivery, Ct));
        foreach (var delivery in new[]
        {
            Delivery with { Address = LiveNoticeAddress.Tenant(member.TenantId) },
            Delivery with { Address = LiveNoticeAddress.User(Guid.CreateVersion7()) },
            Delivery with { Notice = Delivery.Notice with { CompanyId = Guid.CreateVersion7() } },
            Delivery with { Notice = Delivery.Notice with { Kind = LiveNoticeKind.Account } },
        })
            Assert.False(await guard.IsVisibleAsync(member.UserId, Access.Business, member.TenantId, delivery, Ct));
    }

    private Task<bool> VisibleAsync(HelpdeskLiveNoticeGuard guard) =>
        guard.IsVisibleAsync(member.UserId, Access.Business, member.TenantId, Delivery, Ct);

    private HelpdeskLiveNoticeGuard Guard(HelpdeskRequestScope? scope, Action? reading = null) =>
        new(member.Guard, InterfaceStub.Of<IHelpdeskRequestReader>(new()
        {
            [nameof(IHelpdeskRequestReader.FindScopeAsync)] = args =>
            {
                Assert.Equal(id, args[0]);
                reading?.Invoke();
                return Task.FromResult<HelpdeskRequestAccessRow?>(scope.HasValue ? new(scope.Value) : null);
            },
        }));
}

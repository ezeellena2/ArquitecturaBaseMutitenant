using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Helpdesk;

/// <summary>X3. Antes de entregar el identificador se comprueban la adhesión, el permiso y el período actuales.</summary>
public sealed class HelpdeskFollowerNoticeTests
{
    [Fact]
    public async Task A_resolved_request_is_visible_only_while_the_follower_is_still_authorized()
    {
        var actor = new HelpdeskAccessFixture();
        var period = actor.PeriodId;
        var scope = new HelpdeskRequestScope(actor.TenantId, Guid.CreateVersion7(), Guid.CreateVersion7(),
            HelpdeskVisibility.Shared, HelpdeskRequestStatus.Resolved);
        var id = Guid.CreateVersion7();
        var delivery = new LiveNoticeDelivery(LiveNoticeAddress.User(actor.UserId), new(LiveNoticeKind.Helpdesk, id));
        Action? duringRead = null;
        var requests = InterfaceStub.Of<IHelpdeskRequestReader>(new()
        {
            [nameof(IHelpdeskRequestReader.FindScopeAsync)] = args =>
            {
                Assert.Equal(id, args[0]);
                var member = Assert.IsType<HelpdeskMemberAccess>(args[2]);
                Assert.Equal(actor.TenantId, member.TenantId);
                Assert.Equal(actor.UserId, member.UserId);
                duringRead?.Invoke();
                return Task.FromResult<HelpdeskRequestAccessRow?>(new(scope, member.PeriodId == period));
            },
        });
        var guard = new HelpdeskLiveNoticeGuard(actor.Guard, requests);
        Task<bool> VisibleAsync() => guard.IsVisibleAsync(actor.UserId, Access.Business, actor.TenantId,
            delivery, TestContext.Current.CancellationToken);

        Assert.True(await VisibleAsync());
        scope = scope with { Visibility = HelpdeskVisibility.Private };
        Assert.False(await VisibleAsync());
        scope = scope with { Visibility = HelpdeskVisibility.Shared };
        duringRead = () => actor.PeriodId = Guid.CreateVersion7();
        Assert.False(await VisibleAsync());
        duringRead = null;
        Assert.False(await VisibleAsync());
        actor.PeriodId = period;
        duringRead = () => actor.Granted = [];
        Assert.False(await VisibleAsync());
    }
}

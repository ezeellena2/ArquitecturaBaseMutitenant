using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Helpdesk;

/// <summary>SP-08. La campana señala la demora solo al operador que sigue autorizado.</summary>
public sealed class HelpdeskDeliveryNotificationSourceTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private readonly FakeTimeProvider clock = new();
    private readonly Guid actor = Guid.CreateVersion7();
    private readonly Guid id = Guid.CreateVersion7();
    private bool allowed = true;
    private int reads;

    [Fact]
    public async Task Platform_permission_and_installation_are_required_before_querying_and_on_return()
    {
        var context = new NotificationContext(actor, Access.Platform, [PlatformPermissions.Helpdesk.Read]);
        var source = Source();
        Assert.Empty(await source.ListAsync(context with { Access = Access.Business }, Ct));
        Assert.Empty(await source.ListAsync(context with { Access = Access.Consumer }, Ct));
        Assert.Empty(await source.ListAsync(context with { Permissions = [PlatformPermissions.Settings.Manage] }, Ct));
        Assert.Empty(await source.ListAsync(context with { UserId = Guid.CreateVersion7() }, Ct));
        Assert.Empty(await Source(installed: false).ListAsync(context, Ct));
        allowed = false;
        Assert.Empty(await source.ListAsync(context, Ct));
        Assert.Equal(0, reads);
        allowed = true;
        Assert.Empty(await Source(revoke: true).ListAsync(context, Ct));
        Assert.Equal(1, reads);
    }

    [Fact]
    public async Task A_delayed_notice_is_stable_and_includes_no_title_author_or_organization()
    {
        var context = new NotificationContext(actor, Access.Platform, [PlatformPermissions.Helpdesk.Read]);
        var source = Source();
        var notice = Assert.Single(await source.ListAsync(context, Ct));
        Assert.Equal("helpdeskDeliveryDelayed", notice.Kind);
        Assert.Equal($"helpdeskDeliveryDelayed:{id:N}", notice.Id);
        Assert.Equal($"/plataforma/soporte/{id:D}", notice.Link);
        Assert.Empty(notice.Params);
        Assert.False(notice.Read);
        Assert.Equal(clock.GetUtcNow().UtcDateTime.AddMinutes(-1), notice.OccurredAtUtc);
        Assert.Equal(notice.Id, Assert.Single(await source.ListAsync(context, Ct)).Id);
    }

    private HelpdeskDeliveryNotificationSource Source(bool installed = true, bool revoke = false)
    {
        var current = InterfaceStub.Of<ICurrentUser>(new()
        {
            ["get_Access"] = _ => Access.Platform,
            ["get_UserId"] = _ => actor,
            ["get_IntegrationCredentialId"] = _ => null,
        });
        var permissions = InterfaceStub.Of<IPlatformPermissionService>(new()
        {
            [nameof(IPlatformPermissionService.HasPermissionAsync)] = args =>
                Task.FromResult(allowed && actor.Equals(args[0]) && PlatformPermissions.Helpdesk.Read.Equals(args[1])),
        });
        var inbox = InterfaceStub.Of<IPlatformHelpdeskReader>(new()
        {
            [nameof(IPlatformHelpdeskReader.ListDelayedAsync)] = args =>
            {
                reads++;
                Assert.Equal(clock.GetUtcNow().UtcDateTime.AddHours(-1), args[0]);
                Assert.Equal(NotificationListResponse.Limit, args[1]);
                if (revoke) allowed = false;
                return Task.FromResult<IReadOnlyList<HelpdeskDelayedDeliveryRow>>([new(id, clock.GetUtcNow().UtcDateTime.AddMinutes(-61))]);
            },
        });
        return new(new(current, permissions, new(installed, false)), inbox, clock);
    }
}

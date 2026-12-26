using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Forms;

/// <summary>
/// Quién se entera al momento de un cambio en las carpetas (E26): cada persona que tiene su menú, también quien solo carga o solo aprueba, y
/// nadie con el módulo apagado.
/// </summary>
public sealed class FormsLiveNoticeGuardTests
{
    private static readonly Guid TenantId = Guid.NewGuid();

    [Theory]
    [InlineData(Permissions.Forms.Manage, true)]
    [InlineData(Permissions.Forms.Read, true)]
    [InlineData(Permissions.Forms.RecordsRead, true)]
    [InlineData(Permissions.Forms.RecordsCreate, true)]
    [InlineData(Permissions.Forms.ApprovalsDecide, true)]
    [InlineData(Permissions.Forms.CatalogsManage, false)]
    public async Task A_folder_change_reaches_who_has_the_folder_menu_and_nobody_with_the_module_off(string permission, bool reached)
    {
        Assert.Equal(reached, await IsVisibleAsync(permission, moduleOn: true));
        Assert.False(await IsVisibleAsync(permission, moduleOn: false));
    }

    private static Task<bool> IsVisibleAsync(string permission, bool moduleOn)
    {
        var features = InterfaceStub.Of<IFeatureService>(new() { [nameof(IFeatureService.IsEnabledAsync)] = _ => Task.FromResult(moduleOn) });
        var permissions = InterfaceStub.Of<IPermissionService>(new()
        {
            [nameof(IPermissionService.HasPermissionAsync)] = args => Task.FromResult(permission.Equals(args[1])),
        });
        var delivery = new LiveNoticeDelivery(LiveNoticeAddress.Tenant(TenantId), new LiveNotice(LiveNoticeKind.Forms, Guid.NewGuid()));
        return new FormsLiveNoticeGuard(features, permissions).IsVisibleAsync(Guid.NewGuid(), Access.Business, TenantId, delivery,
            TestContext.Current.CancellationToken);
    }
}

using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Helpdesk;

/// <summary>La misma relación y la autorización vigente rigen el original y la miniatura en ambos accesos.</summary>
public sealed class HelpdeskFileUseContributorTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private readonly HelpdeskAccessFixture actor = new();
    private readonly StoredFileReadTarget target = new(Guid.CreateVersion7(), Guid.CreateVersion7());
    private bool allowed = true;

    [Fact]
    public async Task Definition_cleans_only_png_and_jpeg_and_rechecks_period_permission_and_link()
    {
        var policy = Policy(Access.Business);
        var use = Assert.Single(policy.Uses);
        Assert.Equal(HelpdeskCapture.Use, use.Key);
        Assert.Same(ImageSanitization.KeepSize, use.ImageSanitization);
        Assert.Equal([FileMediaTypes.Jpeg, FileMediaTypes.Png], use.Types.Keys.Order(StringComparer.Ordinal));
        Assert.True(use.CreateImageThumbnail);
        Assert.True(await policy.CanReadAsync(target, Ct));
        Assert.False(await policy.CanReadAsync(target with { ResourceId = Guid.CreateVersion7() }, Ct));
        Assert.False(await policy.CanReadAsync(target with { FileId = Guid.CreateVersion7() }, Ct));
        Assert.False(await policy.CanReadAsync(target with { ParentId = actor.TenantId }, Ct));
        actor.PeriodId = Guid.CreateVersion7();
        Assert.False(await policy.CanReadAsync(target, Ct));
        actor.Granted = [Permissions.Helpdesk.ReadAll];
        Assert.True(await policy.CanReadAsync(target, Ct));
        actor.CredentialId = Guid.CreateVersion7();
        Assert.False(await policy.CanReadAsync(target, Ct));
        actor.CredentialId = null;
        actor.Enabled = false;
        Assert.False(await policy.CanReadAsync(target, Ct));
    }

    [Fact]
    public async Task Platform_needs_the_entered_scope_and_current_permission_on_every_read()
    {
        var policy = Policy(Access.Platform);
        var entered = target with { ParentId = actor.TenantId };
        Assert.False(await policy.CanReadAsync(target, Ct));
        Assert.False(await policy.CanReadAsync(entered with { ParentId = Guid.CreateVersion7() }, Ct));
        Assert.False(await policy.CanReadAsync(entered with { FileId = Guid.CreateVersion7() }, Ct));
        Assert.True(await policy.CanReadAsync(entered, Ct));
        allowed = false;
        Assert.False(await policy.CanReadAsync(entered, Ct));
    }

    private HelpdeskFileUseContributor Policy(Access access)
    {
        var scope = new HelpdeskRequestScope(actor.TenantId, actor.UserId, actor.PeriodId,
            HelpdeskVisibility.Private, HelpdeskRequestStatus.Received);
        var reader = InterfaceStub.Of<IHelpdeskRequestReader>(new()
        {
            [nameof(IHelpdeskRequestReader.FindCaptureScopeAsync)] = args => Task.FromResult<HelpdeskRequestAccessRow?>(
                Equals(target.ResourceId, args[0]) && Equals(target.FileId, args[1]) ? new(scope) : null),
        });
        var user = InterfaceStub.Of<ICurrentUser>(new()
        {
            ["get_UserId"] = _ => actor.UserId,
            ["get_Access"] = _ => access,
            ["get_IntegrationCredentialId"] = _ => actor.CredentialId,
        });
        var permissions = InterfaceStub.Of<IPlatformPermissionService>(new()
        {
            [nameof(IPlatformPermissionService.HasPermissionAsync)] = args =>
            {
                Assert.Equal(actor.UserId, args[0]);
                Assert.Equal(PlatformPermissions.Helpdesk.Read, args[1]);
                return Task.FromResult(allowed);
            },
        });
        return new(actor.Guard, reader, user, new FakeTenantContext { TenantId = actor.TenantId }, permissions, new(true, false));
    }
}

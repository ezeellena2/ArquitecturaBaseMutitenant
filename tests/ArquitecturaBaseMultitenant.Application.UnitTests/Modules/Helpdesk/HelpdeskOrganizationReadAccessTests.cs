using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Helpdesk;

/// <summary>B15. El informe de lectura total opera con la credencial y jamás hereda el vínculo de un pedido propio.</summary>
public sealed class HelpdeskOrganizationReadAccessTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private readonly HelpdeskAccessFixture actor = new()
    {
        CredentialId = Guid.CreateVersion7(),
        Granted = [Permissions.Helpdesk.ReadAll],
    };

    [Fact]
    public async Task Credential_can_read_in_its_organization_but_never_as_the_person()
    {
        var access = (await ReadAllAsync()).Value;
        Assert.True(access.CanReadAll);
        Assert.Null(access.Member);
        Assert.Equal(actor.CredentialId, access.CredentialId);
        var request = new HelpdeskRequestScope(actor.TenantId, actor.UserId, actor.PeriodId,
            HelpdeskVisibility.Private, HelpdeskRequestStatus.Resolved);
        Assert.True(access.Policy.CanRead(request));
        Assert.False(access.Policy.CanRead(request with { TenantId = Guid.CreateVersion7() }));
        Assert.False(access.Policy.IsOwn(request));
        Assert.False(access.Policy.IsOwn(request with { AuthorId = null, AuthorPeriodId = null }));
        Assert.True((await actor.Guard.CheckRequesterAsync(Ct)).IsFailure);
        Assert.True((await actor.Guard.CheckReadAsync(all: true, allowIntegration: false, Ct)).IsFailure);
        Assert.True(access.SameActor((await ReadAllAsync()).Value));
    }

    [Fact]
    public async Task Request_permission_cannot_replace_revoked_read_all_and_module_is_checked_again()
    {
        Assert.True((await ReadAllAsync()).IsSuccess);
        actor.Granted = [Permissions.Helpdesk.Request];
        Assert.Equal(ErrorType.Forbidden, (await ReadAllAsync()).Error.Type);
        actor.Granted = [Permissions.Helpdesk.ReadAll];
        actor.Enabled = false;
        Assert.Equal(ErrorType.NotFound, (await ReadAllAsync()).Error.Type);
    }

    [Fact]
    public async Task Identical_grants_cannot_rebind_the_result_to_another_credential_or_period()
    {
        var first = (await ReadAllAsync()).Value;
        actor.CredentialId = Guid.CreateVersion7();
        Assert.False(first.SameActor((await ReadAllAsync()).Value));
        actor.CredentialId = null;
        var member = (await ReadAllAsync()).Value;
        Assert.False(member.SameActor(first));
        Assert.False(first.SameActor(member));
        actor.PeriodId = Guid.CreateVersion7();
        Assert.False(member.SameActor((await ReadAllAsync()).Value));
    }

    private Task<Result<HelpdeskReadAccess>> ReadAllAsync() =>
        actor.Guard.CheckReadAsync(all: true, allowIntegration: true, Ct);
}

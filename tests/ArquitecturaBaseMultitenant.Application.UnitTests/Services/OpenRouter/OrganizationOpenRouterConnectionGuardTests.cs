using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Caching;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.OpenRouter;
using ArquitecturaBaseMultitenant.Application.Models.Tenancy;
using ArquitecturaBaseMultitenant.Application.Services.OpenRouter;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Services.OpenRouter;

/// <summary>La sesión acredita identidad. La administración depende además del ámbito y los permisos vigentes.</summary>
public sealed class OrganizationOpenRouterConnectionGuardTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Status_needs_manage_and_testing_or_saving_also_needs_recent_authentication()
    {
        var f = new Fixture();
        var guard = f.Guard;
        var actor = (await guard.AuthorizeAsync(false, Ct)).Value;
        Assert.Equal(f.Actor, actor);
        Assert.Equal(nameof(OrganizationOpenRouterActor), actor.ToString());
        Assert.True((await guard.AuthorizeAsync(true, Ct, actor)).IsSuccess);
        f.ExpireProof();
        Assert.Equal(Fixture.Expired, (await guard.AuthorizeAsync(true, Ct, actor)).Error);
        Assert.True((await guard.AuthorizeAsync(false, Ct, actor)).IsSuccess);
        f.Grants = [Permissions.Settings.Read];
        Assert.Equal(AccessErrors.Wrong, (await guard.AuthorizeAsync(false, Ct)).Error);
    }

    [Theory]
    [InlineData("consumer")]
    [InlineData("operator")]
    [InlineData("technical")]
    [InlineData("platform-session")]
    [InlineData("personal")]
    [InlineData("missing-user")]
    [InlineData("missing-organization")]
    [InlineData("another-user")]
    [InlineData("another-organization")]
    [InlineData("empty-session")]
    [InlineData("empty-period")]
    [InlineData("inactive")]
    [InlineData("expired-session")]
    public async Task The_port_cannot_replace_the_current_business_identity(string change)
    {
        var f = new Fixture();
        switch (change)
        {
            case "consumer": f.AccessKind = Access.Consumer; break;
            case "operator": f.AccessKind = Access.Platform; break;
            case "technical": f.Credential = Guid.CreateVersion7(); break;
            case "platform-session": f.PlatformSession = Guid.CreateVersion7(); break;
            case "personal": f.Tenant.TenantKind = TenantKind.Personal; break;
            case "missing-user": f.UserId = null; break;
            case "missing-organization": f.Tenant.TenantId = null; break;
            case "another-user": f.Actor = f.Actor with { UserId = Guid.CreateVersion7() }; break;
            case "another-organization": f.Actor = f.Actor with { OrganizationId = Guid.CreateVersion7() }; break;
            case "empty-session": f.Actor = f.Actor with { SessionId = Guid.Empty }; break;
            case "empty-period": f.Actor = f.Actor with { PeriodId = Guid.Empty }; break;
            case "inactive": f.AccountStatus = UserStatus.Suspended; break;
            case "expired-session": f.ValidSession = false; break;
            default: throw new ArgumentOutOfRangeException(nameof(change));
        }
        Assert.Equal(AccessErrors.Wrong, (await f.Guard.AuthorizeAsync(false, Ct)).Error);
        Assert.Equal(0, f.PermissionReads);
    }

    [Fact]
    public async Task Revalidation_refreshes_account_organization_and_membership_even_with_an_active_period()
    {
        var f = new Fixture();
        var guard = f.Guard;
        var actor = (await guard.AuthorizeAsync(true, Ct)).Value;
        f.AccountStatus = null;
        Assert.Equal(AccessErrors.Wrong, (await guard.AuthorizeAsync(true, Ct, actor)).Error);
        f.AccountStatus = UserStatus.Active;
        f.OrganizationStatus = TenantStatus.Suspended;
        Assert.Equal(AccessErrors.Wrong, (await guard.AuthorizeAsync(true, Ct, actor)).Error);
        f.OrganizationStatus = TenantStatus.Active;
        f.MembershipStatus = MemberStatus.Removed;
        Assert.Equal(AccessErrors.Wrong, (await guard.AuthorizeAsync(true, Ct, actor)).Error);
        Assert.Equal(1, f.PermissionReads);
        f.MembershipStatus = MemberStatus.Active;
        Assert.True((await guard.AuthorizeAsync(true, Ct, actor)).IsSuccess);
    }

    [Fact]
    public async Task An_active_session_does_not_replace_the_current_membership_or_account()
    {
        var f = new Fixture();
        var member = f.Member!;
        foreach (var invalid in new MemberRow?[]
        {
            null, member with { Status = MemberStatus.Removed }, member with { UserStatus = UserStatus.Suspended },
            member with { TenantId = Guid.CreateVersion7() }, member with { UserId = Guid.CreateVersion7() },
            member with { PeriodId = null }, member with { PeriodId = Guid.CreateVersion7() },
        })
        {
            f.Member = invalid;
            Assert.Equal(AccessErrors.Wrong, (await f.Guard.AuthorizeAsync(true, Ct)).Error);
        }
        Assert.Equal(0, f.PermissionReads);
    }

    [Theory]
    [InlineData("session")]
    [InlineData("rejoin")]
    [InlineData("organization")]
    public async Task Another_valid_scope_cannot_resume_an_authorized_operation(string change)
    {
        var f = new Fixture();
        var guard = f.Guard;
        var original = (await guard.AuthorizeAsync(true, Ct)).Value;
        f.Actor = change switch
        {
            "session" => original with { SessionId = Guid.CreateVersion7() },
            "rejoin" => original with { PeriodId = Guid.CreateVersion7() },
            "organization" => original with { OrganizationId = Guid.CreateVersion7() },
            _ => throw new ArgumentOutOfRangeException(nameof(change)),
        };
        f.Tenant.TenantId = f.Actor.OrganizationId;
        f.Member = f.Member! with { TenantId = f.Actor.OrganizationId, PeriodId = f.Actor.PeriodId };
        Assert.True((await guard.AuthorizeAsync(true, Ct)).IsSuccess);
        Assert.Equal(AccessErrors.Wrong, (await guard.AuthorizeAsync(true, Ct, original)).Error);
    }

    [Fact]
    public async Task A_revocation_while_waiting_for_the_lock_invalidates_the_cached_permission_before_delivery()
    {
        var f = new Fixture();
        var guard = f.Guard;
        var original = (await guard.AuthorizeAsync(true, Ct)).Value;
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        async Task<Result<OrganizationOpenRouterActor>> AfterLockAsync()
        {
            await release.Task.WaitAsync(Ct);
            return await guard.AuthorizeAsync(true, Ct, original);
        }
        var pending = AfterLockAsync();
        f.Grants = [];
        release.SetResult();
        Assert.Equal(AccessErrors.Wrong, (await pending).Error);
        Assert.Equal(2, f.PermissionReads);
        f.Grants = [Permissions.Settings.Manage];
        Assert.True((await guard.AuthorizeAsync(true, Ct, original)).IsSuccess);
    }

    [Theory]
    [InlineData("proof")]
    [InlineData("session")]
    [InlineData("organization")]
    [InlineData("credential")]
    public async Task An_access_change_during_permission_lookup_is_seen_before_returning(string change)
    {
        var f = new Fixture();
        f.DuringPermissionRead = () =>
        {
            switch (change)
            {
                case "proof": f.ExpireProof(); break;
                case "session": f.Actor = f.Actor with { SessionId = Guid.CreateVersion7() }; break;
                case "organization": f.Tenant.TenantId = Guid.CreateVersion7(); break;
                case "credential": f.Credential = Guid.CreateVersion7(); break;
            }
        };
        var result = await f.Guard.AuthorizeAsync(true, Ct);
        Assert.Equal(change == "proof" ? Fixture.Expired : AccessErrors.Wrong, result.Error);
    }

    [Fact]
    public async Task Cancellation_while_reading_permissions_cannot_release_an_authorization()
    {
        var f = new Fixture();
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        f.DuringPermissionRead = cancel.Cancel;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => f.Guard.AuthorizeAsync(false, cancel.Token));
    }

    private sealed class Fixture : IOrganizationOpenRouterSession
    {
        internal static readonly Error Expired = Error.Forbidden("Test.Proof.Expired", "Expired proof.");
        private readonly FakeTimeProvider clock = new();
        private readonly DateTimeOffset expires;
        private IReadOnlyList<string>? cached;
        public OrganizationOpenRouterActor Actor { get; set; } =
            new(Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7());
        public Guid? UserId { get; set; }
        public Guid? Credential { get; set; }
        public Guid? PlatformSession { get; set; }
        public Access AccessKind { get; set; } = Access.Business;
        public FakeTenantContext Tenant { get; } = new() { TenantKind = TenantKind.Business };
        public UserStatus? AccountStatus { get; set; } = UserStatus.Active;
        public TenantStatus? OrganizationStatus { get; set; } = TenantStatus.Active;
        public MemberStatus? MembershipStatus { get; set; } = MemberStatus.Active;
        private (UserStatus? Account, TenantStatus? Organization, MemberStatus? Membership)? snapshot;
        private (UserStatus? Account, TenantStatus? Organization, MemberStatus? Membership) Status =>
            snapshot ??= (AccountStatus, OrganizationStatus, MembershipStatus);
        public bool ValidSession { get; set; } = true;
        public MemberRow? Member { get; set; }
        public IReadOnlyList<string> Grants { get; set; } = [Permissions.Settings.Manage];
        public int PermissionReads { get; private set; }
        public Action? DuringPermissionRead { get; set; }

        public Fixture()
        {
            expires = clock.GetUtcNow().AddTicks(1);
            Tenant.TenantId = Actor.OrganizationId;
            UserId = Actor.UserId;
            Member = new(Actor.OrganizationId, Actor.UserId, MemberStatus.Active, UserStatus.Active, null, Actor.PeriodId);
        }

        public void ExpireProof() => clock.SetUtcNow(expires);

        public Task<Result<OrganizationOpenRouterActor>> ReadAsync(bool requireRecent, CancellationToken ct)
        {
            if (!ValidSession) return Task.FromResult<Result<OrganizationOpenRouterActor>>(AccessErrors.Wrong);
            if (requireRecent && clock.GetUtcNow() >= expires)
                return Task.FromResult<Result<OrganizationOpenRouterActor>>(Expired);
            return Task.FromResult<Result<OrganizationOpenRouterActor>>(Actor);
        }

        public OrganizationOpenRouterConnectionGuard Guard => new(
            InterfaceStub.Of<ICurrentUser>(new()
            {
                ["get_UserId"] = _ => UserId,
                ["get_Access"] = _ => AccessKind,
                ["get_IntegrationCredentialId"] = _ => Credential,
                ["get_PlatformSessionId"] = _ => PlatformSession,
            }), Tenant, this,
            InterfaceStub.Of<IAccessStatusCache>(new()
            {
                [nameof(IAccessStatusCache.GetUserStatusAsync)] = args =>
                {
                    Assert.Equal(UserId, args[0]);
                    return Task.FromResult(Status.Account);
                },
                [nameof(IAccessStatusCache.GetMemberStatusAsync)] = args =>
                {
                    Assert.Equal(UserId, args[0]);
                    Assert.Equal(Tenant.TenantId, args[1]);
                    Assert.Equal(TenantKind.Business, args[2]);
                    return Task.FromResult(Status.Membership);
                },
            }),
            InterfaceStub.Of<ITenantStatusCache>(new()
            {
                [nameof(ITenantStatusCache.GetStatusAsync)] = args =>
                {
                    Assert.Equal(Tenant.TenantId, args[0]);
                    return Task.FromResult(Status.Organization);
                },
            }),
            InterfaceStub.Of<IMemberReader>(new()
            {
                [nameof(IMemberReader.FindByUserIdAsync)] = args =>
                {
                    Assert.Equal(UserId, args[0]);
                    return Task.FromResult(Member);
                },
            }),
            InterfaceStub.Of<IPermissionService>(new()
            {
                [nameof(IPermissionService.GetOrganizationPermissionsAsync)] = args =>
                {
                    Assert.Equal(UserId, args[0]);
                    PermissionReads++;
                    DuringPermissionRead?.Invoke();
                    return Task.FromResult(cached ??= Grants);
                },
            }),
            InterfaceStub.Of<IRequestCacheGenerations>(new()
            {
                [nameof(IRequestCacheGenerations.RefreshOnNextRead)] = _ =>
                {
                    snapshot = null;
                    cached = null;
                    return null;
                },
            }));
    }
}

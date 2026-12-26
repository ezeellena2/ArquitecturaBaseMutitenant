using System.Reflection;
using System.Security.Claims;
using ArquitecturaBaseMultitenant.Api.Authentication;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Api.Tenancy;
using ArquitecturaBaseMultitenant.Application.Configuration.Auth;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Organization;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Auth;
using ArquitecturaBaseMultitenant.Application.Models.Identity;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using OpenIddict.Abstractions;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Auth;

/// <summary>
/// Comprueba los claims emitidos y reconstruidos durante el refresh. Protege el acceso seleccionado, los
/// datos vigentes, el instante UTC de inicio de sesión y la revisión de los datos con la que se entró a una organización.
/// </summary>
public sealed class PrincipalFactoryTests
{
    private static readonly Guid UserId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid PersonalId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid BusinessId = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid PlatformSessionId = Guid.Parse("44444444-4444-4444-4444-444444444444");

    [Theory]
    [InlineData(Access.Consumer, TenantKind.Personal)]
    [InlineData(Access.Business, TenantKind.Business)]
    public async Task Refresh_outside_platform_rejects_revoked_security_stamp_preserves_matching_stamp_and_accepts_unstamped_grant(
        Access access, TenantKind kind)
    {
        var ct = TestContext.Current.CancellationToken;
        var tenantId = access == Access.Consumer ? PersonalId : BusinessId;
        var (factory, _, _, signIn) = CreateFactory(new ConnectUser(Account(), access, tenantId, kind));
        var principal = await factory.CreateAsync(UserId, access, tenantId, [Scopes.OpenId], ct);

        Assert.NotNull(principal);
        Assert.Equal("stamp-1", principal.GetClaim(BrowserSessionKeys.SecurityStamp));
        Assert.Empty(principal.FindFirst(BrowserSessionKeys.SecurityStamp)!.GetDestinations());

        var same = await factory.RefreshAsync(principal, ct);
        Assert.NotNull(same);
        Assert.Equal("stamp-1", same.GetClaim(BrowserSessionKeys.SecurityStamp));

        signIn.SecurityStamp = "stamp-2";
        Assert.Null(await factory.RefreshAsync(principal, ct));

        // ADR 0060: el grant sin sello que emitió la versión anterior sigue valiendo mientras conviven, sin tomar el sello actual.
        var withoutStamp = principal.Clone();
        ((ClaimsIdentity)withoutStamp.Identity!).RemoveClaim(
            withoutStamp.FindFirst(BrowserSessionKeys.SecurityStamp)!);
        var unstamped = await factory.RefreshAsync(withoutStamp, ct);
        Assert.NotNull(unstamped);
        Assert.Null(unstamped.GetClaim(BrowserSessionKeys.SecurityStamp));
    }

    [Fact]
    public async Task Session_start_round_trips_as_utc_when_it_has_no_fractional_seconds()
    {
        var startedAtUtc = new DateTime(2026, 9, 30, 12, 0, 0, DateTimeKind.Utc);
        var (factory, _, _, _) = CreateFactory(new ConnectUser(Account(), Access.Consumer, PersonalId, TenantKind.Personal));

        var principal = await factory.CreateAsync(UserId, Access.Consumer, PersonalId,
            [Scopes.OpenId], TestContext.Current.CancellationToken, startedAtUtc);

        Assert.NotNull(principal);
        var claim = principal.GetClaim(BrowserSessionKeys.StartedAtUtc);
        Assert.Equal(startedAtUtc, BrowserSessionKeys.ReadStartedAtUtc(claim));
    }

    [Theory]
    [InlineData(Access.Consumer, TenantKind.Personal)]
    [InlineData(Access.Business, TenantKind.Business)]
    public async Task Access_token_contains_only_identity_and_the_selected_access(Access access, TenantKind kind)
    {
        var tenantId = access == Access.Consumer ? PersonalId : BusinessId;
        var (factory, _, _, _) = CreateFactory(new ConnectUser(Account(), access, tenantId, kind));

        var principal = await factory.CreateAsync(UserId, access, tenantId,
            [Scopes.OpenId, Scopes.Profile, Scopes.Email, "api"], TestContext.Current.CancellationToken);

        Assert.NotNull(principal);
        Assert.Equal(UserId.ToString("D"), principal.GetClaim(Claims.Subject));
        Assert.Equal("Ana", principal.GetClaim(Claims.Name));
        Assert.Equal("ana@example.test", principal.GetClaim(Claims.Email));
        Assert.Equal(access.ToString().ToLowerInvariant(), principal.GetClaim(TenantClaimTypes.Access));
        Assert.Equal(tenantId.ToString("D"), principal.GetClaim(TenantClaimTypes.TenantId));
        Assert.Equal(kind.ToString().ToLowerInvariant(), principal.GetClaim(TenantClaimTypes.TenantKind));
        Assert.Null(principal.GetClaim(Claims.Role));
        Assert.DoesNotContain(principal.Claims, claim => claim.Type.Contains("permission", StringComparison.OrdinalIgnoreCase));
        Assert.Equal([Destinations.AccessToken, Destinations.IdentityToken],
            principal.FindFirst(Claims.Subject)!.GetDestinations());
        Assert.Equal([Destinations.AccessToken, Destinations.IdentityToken],
            principal.FindFirst(TenantClaimTypes.Access)!.GetDestinations());
        Assert.Equal([Destinations.AccessToken, Destinations.IdentityToken],
            principal.FindFirst(TenantClaimTypes.TenantId)!.GetDestinations());
        Assert.Equal([Destinations.AccessToken, Destinations.IdentityToken],
            principal.FindFirst(TenantClaimTypes.TenantKind)!.GetDestinations());
        Assert.Equal([Destinations.AccessToken, Destinations.IdentityToken],
            principal.FindFirst(Claims.Name)!.GetDestinations());
        Assert.Equal([Destinations.AccessToken, Destinations.IdentityToken],
            principal.FindFirst(Claims.Email)!.GetDestinations());
    }

    [Fact]
    public async Task Platform_access_has_no_tenant_and_refresh_revalidates_the_access()
    {
        var (factory, connect, _, _) = CreateFactory(new ConnectUser(Account(), Access.Platform, null, null));
        var principal = await factory.CreateAsync(UserId, Access.Platform, null,
            [Scopes.OpenId], TestContext.Current.CancellationToken, browserSessionId: "browser-session");

        Assert.NotNull(principal);
        Assert.Equal("platform", principal.GetClaim(TenantClaimTypes.Access));
        Assert.Equal(PlatformSessionId.ToString("D"), principal.GetClaim(BrowserSessionKeys.PlatformSessionId));
        Assert.Equal([Destinations.AccessToken], principal.FindFirst(BrowserSessionKeys.PlatformSessionId)!.GetDestinations());
        Assert.Null(principal.GetClaim(TenantClaimTypes.TenantId));
        Assert.Null(principal.GetClaim(TenantClaimTypes.TenantKind));
        Assert.Equal([Destinations.AccessToken], principal.FindFirst(Claims.Name)!.GetDestinations());
        Assert.Equal([Destinations.AccessToken], principal.FindFirst(Claims.Email)!.GetDestinations());

        connect.Response = Result.Failure<ConnectUser>(UserErrors.NotFound);
        var refreshed = await factory.RefreshAsync(principal, TestContext.Current.CancellationToken);

        Assert.Null(refreshed);
        Assert.Equal(Access.Platform, connect.LastAccess);
        Assert.Null(connect.LastTenantId);
    }

    [Fact]
    public async Task Platform_tokens_need_a_current_second_factor_session()
    {
        var (factory, _, sessions, _) = CreateFactory(new ConnectUser(Account(), Access.Platform, null, null));
        var ct = TestContext.Current.CancellationToken;

        // Sin la cookie de una sesión de Plataforma, o con una sin segundo factor vigente, no hay tokens (E9).
        Assert.Null(await factory.CreateAsync(UserId, Access.Platform, null, [Scopes.OpenId], ct));
        sessions.Current = false;
        Assert.Null(await factory.CreateAsync(UserId, Access.Platform, null, [Scopes.OpenId], ct, browserSessionId: "browser-session"));

        sessions.Current = true;
        var principal = await factory.CreateAsync(UserId, Access.Platform, null, [Scopes.OpenId], ct, browserSessionId: "browser-session");
        Assert.NotNull(principal);
        Assert.NotNull(await factory.RefreshAsync(principal, ct));
        // Se cerraron las sesiones, se quitó el operador o se restableció su factor: el refresh ya no entrega tokens.
        sessions.Current = false;
        Assert.Null(await factory.RefreshAsync(principal, ct));
    }

    [Fact]
    public async Task Refresh_drops_stale_email_and_preserves_the_selected_business_tenant()
    {
        var (factory, connect, _, _) = CreateFactory(new ConnectUser(Account(), Access.Business, BusinessId, TenantKind.Business));
        var principal = await factory.CreateAsync(UserId, Access.Business, BusinessId,
            [Scopes.OpenId, Scopes.Email], TestContext.Current.CancellationToken);
        Assert.NotNull(principal);
        ((ClaimsIdentity)principal.Identity!).AddClaim(new Claim(Claims.Role, "stale-role"));
        ((ClaimsIdentity)principal.Identity!).AddClaim(new Claim("permissions", "stale-permission"));
        const string sessionStartedAtUtc = "2026-09-30T12:00:00.1234567Z";
        ((ClaimsIdentity)principal.Identity!).AddClaim(new Claim("session_started_at", sessionStartedAtUtc));

        connect.Response = Result.Success(new ConnectUser(Account(email: null, name: "Ana nueva"),
            Access.Business, BusinessId, TenantKind.Business));
        var refreshed = await factory.RefreshAsync(principal, TestContext.Current.CancellationToken);

        Assert.NotNull(refreshed);
        Assert.Equal(sessionStartedAtUtc, refreshed.GetClaim("session_started_at"));
        Assert.Equal([Destinations.AccessToken], refreshed.FindFirst("session_started_at")!.GetDestinations());
        Assert.Equal("Ana nueva", refreshed.GetClaim(Claims.Name));
        Assert.Null(refreshed.GetClaim(Claims.Email));
        Assert.Equal(BusinessId.ToString("D"), refreshed.GetClaim(TenantClaimTypes.TenantId));
        Assert.Null(refreshed.GetClaim(Claims.Role));
        Assert.Null(refreshed.GetClaim("permissions"));
        Assert.Equal(Access.Business, connect.LastAccess);
        Assert.Equal(BusinessId, connect.LastTenantId);
    }

    /// <summary>E10-H, K1: una pantalla de antes del traslado sigue siendo de antes aunque su token se renueve.</summary>
    [Fact]
    public async Task Refresh_keeps_the_tenant_revision_and_only_entering_again_takes_the_current_one()
    {
        var ct = TestContext.Current.CancellationToken;
        var availability = new SimulatedTenantAvailability();
        var (factory, _, _, _) = CreateFactory(new ConnectUser(Account(), Access.Business, BusinessId, TenantKind.Business), availability);
        // Sin elegir organización: la revisión es la de la que se abrió.
        async Task<ClaimsPrincipal> EnterAsync() => (await factory.CreateAsync(UserId, Access.Business, null, [Scopes.OpenId], ct))!;
        async Task<string?> RefreshedAsync(ClaimsPrincipal stored) =>
            (await factory.RefreshAsync(stored, ct))!.GetClaim(TenantClaimTypes.TenantRevision);

        var neverMoved = await EnterAsync();
        Assert.Null(neverMoved.GetClaim(TenantClaimTypes.TenantRevision));

        availability.Reopen(BusinessId);
        Assert.Null(await RefreshedAsync(neverMoved));
        var entered = await EnterAsync();
        Assert.Equal("1", entered.GetClaim(TenantClaimTypes.TenantRevision));
        Assert.Equal([Destinations.AccessToken, Destinations.IdentityToken],
            entered.FindFirst(TenantClaimTypes.TenantRevision)!.GetDestinations());

        availability.Reopen(BusinessId);
        Assert.Equal("1", await RefreshedAsync(entered));
        Assert.Equal("2", (await EnterAsync()).GetClaim(TenantClaimTypes.TenantRevision));
    }

    [Fact]
    public async Task Personal_access_never_carries_a_tenant_revision()
    {
        var availability = new SimulatedTenantAvailability();
        availability.Reopen(PersonalId);
        var (factory, _, _, _) = CreateFactory(new ConnectUser(Account(), Access.Consumer, PersonalId, TenantKind.Personal), availability);

        var principal = await factory.CreateAsync(UserId, Access.Consumer, PersonalId, [Scopes.OpenId], TestContext.Current.CancellationToken);

        Assert.NotNull(principal);
        Assert.Null(principal.GetClaim(TenantClaimTypes.TenantRevision));
    }

    [Theory]
    [InlineData(null, 0)]
    [InlineData("3", 3)]
    [InlineData("-1", 0)]
    [InlineData("1.5", 0)]
    [InlineData("uno", 0)]
    [InlineData("99999999999", 0)]
    public void An_unreadable_tenant_revision_counts_as_data_that_never_moved(string? claim, int expected)
    {
        var identity = new ClaimsIdentity();
        if (claim is not null) identity.AddClaim(new Claim(TenantClaimTypes.TenantRevision, claim));

        Assert.Equal(expected, TenantClaimTypes.ReadTenantRevision(new ClaimsPrincipal(identity)));
    }

    private static UserAccountRow Account(string? email = "ana@example.test", string? name = "Ana") =>
        new(UserId, name, "es-AR", "America/Argentina/Buenos_Aires", UserStatus.Active, false,
            email is null ? null : Email.Create(email).Value, null);

    private static (OpenIdPrincipalFactory Factory, ConnectProxy Connect, PlatformSessionProxy Sessions, SignInProxy SignIn) CreateFactory(
        ConnectUser user, ITenantAvailability? availability = null)
    {
        var service = DispatchProxy.Create<IConnectService, ConnectProxy>();
        var proxy = (ConnectProxy)(object)service;
        proxy.Response = Result.Success(user);
        var sessions = DispatchProxy.Create<IPlatformSessionService, PlatformSessionProxy>();
        var signIn = DispatchProxy.Create<ISignInService, SignInProxy>();
        var scopes = DispatchProxy.Create<IOpenIddictScopeManager, ScopeProxy>();
        return (new OpenIdPrincipalFactory(service, sessions, signIn, availability ?? new SimulatedTenantAvailability(), scopes), proxy,
            (PlatformSessionProxy)(object)sessions, (SignInProxy)(object)signIn);
    }

    public class SignInProxy : DispatchProxy
    {
        public string SecurityStamp { get; set; } = "stamp-1";

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => targetMethod?.Name switch
        {
            "GetSecurityStampAsync" => Task.FromResult(SecurityStamp),
            _ => throw new NotSupportedException(targetMethod?.Name),
        };
    }

    public class PlatformSessionProxy : DispatchProxy
    {
        public bool Current { get; set; } = true;

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => targetMethod?.Name switch
        {
            "FindValidSessionAsync" => Task.FromResult(Current ? Result.Success(PlatformSessionId)
                : Result.Failure<Guid>(PlatformReauthenticationErrors.SessionEnded)),
            "CheckSessionAsync" => Task.FromResult(Current && (Guid)args![1]! == PlatformSessionId ? Result.Success()
                : Result.Failure(PlatformReauthenticationErrors.SessionEnded)),
            _ => throw new NotSupportedException(targetMethod?.Name),
        };
    }

    public class ConnectProxy : DispatchProxy
    {
        public Result<ConnectUser> Response { get; set; } = Result.Failure<ConnectUser>(UserErrors.NotFound);
        public Access? LastAccess { get; private set; }
        public Guid? LastTenantId { get; private set; }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            if (targetMethod?.Name != "GetActiveUserAsync" || args is null)
            {
                throw new NotSupportedException(targetMethod?.Name);
            }

            LastAccess = (Access)args[1]!;
            LastTenantId = (Guid?)args[2];
            return Task.FromResult(Response);
        }
    }

    public class ScopeProxy : DispatchProxy
    {
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
            targetMethod?.Name == "ListResourcesAsync"
                ? EmptyResources()
                : throw new NotSupportedException(targetMethod?.Name);

        private static async IAsyncEnumerable<string> EmptyResources()
        {
            await Task.CompletedTask;
            yield break;
        }
    }
}

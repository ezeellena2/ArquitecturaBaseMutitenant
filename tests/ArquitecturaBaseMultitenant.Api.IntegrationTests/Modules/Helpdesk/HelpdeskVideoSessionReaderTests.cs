using System.Security.Claims;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Api.Modules.Helpdesk;
using ArquitecturaBaseMultitenant.Api.RequestContext;
using ArquitecturaBaseMultitenant.Api.Tenancy;
using ArquitecturaBaseMultitenant.Application.Configuration.Auth;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Caching;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Notifications;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Time.Testing;
using OpenIddict.Abstractions;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;

/// <summary>Usa el principal de la petición y dobles de las lecturas centrales. No registra rutas de video.</summary>
public sealed class HelpdeskVideoSessionReaderTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(false, "token")]
    [InlineData(true, "token")]
    [InlineData(false, "account")]
    [InlineData(true, "account")]
    [InlineData(false, "expiry")]
    [InlineData(true, "expiry")]
    [InlineData(false, "member")]
    [InlineData(false, "organization")]
    [InlineData(false, "revision")]
    [InlineData(false, "maintenance")]
    [InlineData(true, "factor")]
    [InlineData(false, "late-expiry")]
    [InlineData(false, "late-token")]
    [InlineData(true, "late-factor")]
    public async Task Every_read_rechecks_the_current_human_session(bool platform, string change)
    {
        var state = new Session(platform);
        var reader = state.Reader();
        var session = await reader.CurrentAsync(Ct);
        Assert.NotNull(session);
        Assert.Equal(state.User, session.UserId);
        Assert.Equal(platform ? state.Factor : state.Token, session.SessionId);
        Assert.Equal(state.TenantId, session.TenantId);
        Assert.Equal(platform ? Access.Platform : Access.Business, session.Access);
        Assert.Equal(state.Clock.GetUtcNow().AddMinutes(1).UtcDateTime, session.ExpiresAtUtc);
        switch (change)
        {
            case "token": state.Valid = false; break;
            case "account": state.Active = false; break;
            case "expiry": state.Clock.Advance(TimeSpan.FromMinutes(1)); break;
            case "member": state.MemberActive = false; break;
            case "organization": state.OrganizationActive = false; break;
            case "revision": state.Availability.Reopen(state.RequiredTenantId); break;
            case "maintenance": state.Availability.Set(state.RequiredTenantId, TenantAvailabilityState.Maintenance); break;
            case "late-expiry": state.OnCheck = () => state.Clock.Advance(TimeSpan.FromMinutes(1)); break;
            case "late-token": state.OnCheck = () => state.HttpContext!.User.SetTokenId(Guid.CreateVersion7().ToString("D")); break;
            case "late-factor":
                state.OnCheck = () => state.HttpContext!.User.SetClaim(BrowserSessionKeys.PlatformSessionId, Guid.CreateVersion7().ToString("D"));
                break;
            case "factor": state.Verified = false; break;
        }
        Assert.Null(await reader.CurrentAsync(Ct));
    }

    [Theory]
    [InlineData("wrong-tenant")]
    [InlineData("technical")]
    [InlineData("no-token")]
    [InlineData("no-expiry")]
    [InlineData("not-access")]
    [InlineData("consumer")]
    [InlineData("no-http")]
    [InlineData("no-factor")]
    [InlineData("platform-tenant")]
    [InlineData("wrong-scheme")]
    public async Task Incomplete_or_inconsistent_identity_never_issues_a_session(string change)
    {
        var state = new Session(change is "no-factor" or "platform-tenant");
        var principal = state.HttpContext!.User;
        switch (change)
        {
            case "wrong-tenant": principal.SetClaim(TenantClaimTypes.TenantId, Guid.CreateVersion7().ToString("D")); break;
            case "technical": principal.SetClaim(TenantClaimTypes.IntegrationCredentialId, Guid.CreateVersion7().ToString("D")); break;
            case "no-token": principal.SetTokenId(null); break;
            case "no-expiry": principal.SetExpirationDate(null); break;
            case "not-access": principal.SetTokenType(TokenTypeIdentifiers.RefreshToken); break;
            case "consumer": principal.SetClaim(TenantClaimTypes.Access, "consumer"); break;
            case "no-http": state.HttpContext = null; break;
            case "no-factor": principal.SetClaim(BrowserSessionKeys.PlatformSessionId, (string?)null); break;
            case "platform-tenant": principal.SetClaim(TenantClaimTypes.TenantId, Guid.CreateVersion7().ToString("D")); break;
            case "wrong-scheme": state.HttpContext.Request.Headers.Authorization = "Basic test"; break;
        }
        Assert.Null(await state.Reader().CurrentAsync(Ct));
    }

    private sealed class Session : IHttpContextAccessor, ITenantContext, IAccessStatusCache, ITenantStatusCache,
        ILiveNoticeTokenReader, IPlatformSessionService
    {
        public Guid User { get; } = Guid.CreateVersion7();
        public Guid Token { get; } = Guid.CreateVersion7();
        public Guid Factor { get; } = Guid.CreateVersion7();
        public FakeTimeProvider Clock { get; } = new();
        public SimulatedTenantAvailability Availability { get; } = new();
        public Action? OnCheck { get; set; }
        public bool Active { get; set; } = true;
        public bool MemberActive { get; set; } = true;
        public bool OrganizationActive { get; set; } = true;
        public bool Verified { get; set; } = true;
        public bool Valid { get; set; } = true;
        public HttpContext? HttpContext { get; set; }
        public Guid? TenantId { get; }
        public TenantKind? TenantKind => TenantId.HasValue ? Domain.Tenancy.TenantKind.Business : null;
        public Guid RequiredTenantId => TenantId!.Value;

        public Session(bool platform)
        {
            TenantId = platform ? null : Guid.CreateVersion7();
            var principal = new ClaimsPrincipal(new ClaimsIdentity("Bearer"));
            principal.SetClaim(Claims.Subject, User.ToString("D"));
            principal.SetClaim(TenantClaimTypes.Access, platform ? "platform" : "business");
            if (platform) principal.SetClaim(BrowserSessionKeys.PlatformSessionId, Factor.ToString("D"));
            else
            {
                principal.SetClaim(TenantClaimTypes.TenantId, RequiredTenantId.ToString("D"));
                principal.SetClaim(TenantClaimTypes.TenantKind, "business");
            }
            principal.SetTokenId(Token.ToString("D"));
            principal.SetTokenType(TokenTypeIdentifiers.AccessToken);
            principal.SetExpirationDate(Clock.GetUtcNow().AddMinutes(1));
            HttpContext = new DefaultHttpContext { User = principal };
            HttpContext.Request.Headers.Authorization = "Bearer synthetic";
        }

        public HelpdeskVideoSessionReader Reader() => new(this, new CurrentUser(this), this, this, this, this, this, Availability, Clock);

        public Task<UserStatus?> GetUserStatusAsync(Guid userId, CancellationToken cancellationToken) =>
            Task.FromResult<UserStatus?>(Active && userId == User ? UserStatus.Active : null);

        public Task<MemberStatus?> GetMemberStatusAsync(Guid userId, Guid tenantId, TenantKind kind, CancellationToken cancellationToken) =>
            Task.FromResult<MemberStatus?>(MemberActive && userId == User && tenantId == TenantId && kind == TenantKind
                ? MemberStatus.Active : null);

        public Task<TenantStatus?> GetStatusAsync(Guid tenantId, CancellationToken cancellationToken) =>
            Task.FromResult<TenantStatus?>(OrganizationActive && tenantId == TenantId ? TenantStatus.Active : null);

        public Task<bool> IsValidAsync(Guid tokenId, CancellationToken cancellationToken)
        {
            OnCheck?.Invoke();
            return Task.FromResult(Valid && tokenId == Token);
        }

        public Task<Result> CheckSessionAsync(Guid userId, Guid platformSessionId, CancellationToken cancellationToken) =>
            Task.FromResult(Verified && userId == User && platformSessionId == Factor
                ? Result.Success() : Result.Failure(PlatformReauthenticationErrors.SessionEnded));

        public Task<Result<Guid>> FindValidSessionAsync(Guid userId, string browserSessionId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<Result> RequireRecentProofAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}

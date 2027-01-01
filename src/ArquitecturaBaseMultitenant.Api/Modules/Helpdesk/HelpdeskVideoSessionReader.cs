using System.Globalization;
using System.Net.Http.Headers;
using ArquitecturaBaseMultitenant.Api.Authentication;
using ArquitecturaBaseMultitenant.Api.Tenancy;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Caching;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Notifications;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Organization;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using OpenIddict.Abstractions;

namespace ArquitecturaBaseMultitenant.Api.Modules.Helpdesk;

/// <summary>Relee la sesión humana del token autenticado al abrir y antes de entregar cada rango de Soporte.</summary>
internal sealed class HelpdeskVideoSessionReader(IHttpContextAccessor http, ICurrentUser user, ITenantContext tenant,
    IAccessStatusCache accounts, ITenantStatusCache organizations, ILiveNoticeTokenReader tokens, IPlatformSessionService platform,
    ITenantAvailability availability, TimeProvider clock) : IHelpdeskVideoSessionReader
{
    public async Task<HelpdeskVideoSession?> CurrentAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (http.HttpContext is not { } context || !IsHumanAccess(context)
            || user.UserId is not { } actor || actor == Guid.Empty
            || !Guid.TryParse(context.User.GetTokenId(), CultureInfo.InvariantCulture, out var tokenId) || tokenId == Guid.Empty
            || context.User.GetExpirationDate() is not { } expiry || expiry <= clock.GetUtcNow()) return null;

        var organization = tenant.TenantId;
        if (user.Access is not { } access || await accounts.GetUserStatusAsync(actor, ct) != UserStatus.Active) return null;
        var sessionId = access switch
        {
            Access.Business => await BusinessAsync(context, actor, tokenId, ct),
            Access.Platform => await PlatformAsync(context, actor, ct),
            _ => null,
        };
        if (sessionId is null || !await tokens.IsValidAsync(tokenId, ct) || expiry <= clock.GetUtcNow()
            || !ReferenceEquals(http.HttpContext, context) || actor != user.UserId || access != user.Access
            || organization != tenant.TenantId || !SameSession(context, access, tokenId, sessionId.Value)) return null;
        ct.ThrowIfCancellationRequested();
        return new(sessionId.Value, actor, access, organization, expiry.UtcDateTime);
    }

    private bool SameSession(HttpContext context, Access access, Guid tokenId, Guid sessionId) =>
        IsHumanAccess(context) && Guid.TryParse(context.User.GetTokenId(), CultureInfo.InvariantCulture, out var current)
        && current == tokenId && (access != Access.Platform || user.PlatformSessionId == sessionId);

    private static bool IsHumanAccess(HttpContext context) =>
        context.User.Identity is { IsAuthenticated: true } identity
        && identity.AuthenticationType != IntegrationCredentialEndpoint.SchemeName
        && !context.User.HasClaim(claim => claim.Type == TenantClaimTypes.IntegrationCredentialId)
        // El principal validado guarda el identificador de tipo, distinto del indicio de revocación.
        && context.User.HasTokenType(OpenIddictConstants.TokenTypeIdentifiers.AccessToken)
        && AuthenticationHeaderValue.TryParse(context.Request.Headers.Authorization.ToString(), out var header)
        && string.Equals(header.Scheme, "Bearer", StringComparison.OrdinalIgnoreCase)
        && !string.IsNullOrWhiteSpace(header.Parameter);

    private async Task<Guid?> BusinessAsync(HttpContext context, Guid actor, Guid tokenId, CancellationToken ct)
    {
        if (tenant.TenantId is not { } id || id == Guid.Empty || tenant.TenantKind != TenantKind.Business
            || !Guid.TryParse(context.User.GetClaim(TenantClaimTypes.TenantId), CultureInfo.InvariantCulture, out var signedId)
            || signedId != id || context.User.GetClaim(TenantClaimTypes.TenantKind) != "business"
            || await organizations.GetStatusAsync(id, ct) != TenantStatus.Active
            || await accounts.GetMemberStatusAsync(actor, id, TenantKind.Business, ct) != MemberStatus.Active) return null;

        var state = await availability.GetAsync(id, ct);
        return state.RejectionFor(TenantClaimTypes.ReadTenantRevision(context.User)) is null ? tokenId : null;
    }

    private async Task<Guid?> PlatformAsync(HttpContext context, Guid actor, CancellationToken ct)
    {
        if (tenant.TenantId.HasValue || tenant.TenantKind.HasValue || context.User.GetClaim(TenantClaimTypes.TenantId) is not null
            || context.User.GetClaim(TenantClaimTypes.TenantKind) is not null
            || user.PlatformSessionId is not { } sessionId || sessionId == Guid.Empty) return null;
        return (await platform.CheckSessionAsync(actor, sessionId, ct)).IsSuccess ? sessionId : null;
    }
}

using System.Collections.Immutable;
using System.Globalization;
using System.Security.Claims;
using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Organization;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Configuration.Auth;
using ArquitecturaBaseMultitenant.Application.Models.Auth;
using ArquitecturaBaseMultitenant.Api.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.IdentityModel.Tokens;
using OpenIddict.Abstractions;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace ArquitecturaBaseMultitenant.Api.Authentication;

/// <summary>
/// Emite claims sólo del acceso elegido, con datos actuales de la cuenta. Plataforma (E9) entrega tokens sólo con la
/// sesión de Plataforma vigente del navegador o del token, la evidencia del segundo factor, y la lleva en un claim. Empresa
/// (E10-H, K1) lleva la revisión de los datos con la que se entró: solo entrar de nuevo toma otra.
/// </summary>
public sealed class OpenIdPrincipalFactory(IConnectService service, IPlatformSessionService platformSessions,
    ISignInService signIn, ITenantAvailability availability, IOpenIddictScopeManager scopeManager)
{
    public async Task<ClaimsPrincipal?> CreateAsync(Guid userId, Access access, Guid? requestedTenantId,
        ImmutableArray<string> scopes, CancellationToken cancellationToken, DateTime? sessionStartedAtUtc = null,
        string? browserSessionId = null, string? securityStamp = null)
    {
        Guid? platformSessionId = null;
        string? activeSecurityStamp = null;
        if (access == Access.Platform)
        {
            if (string.IsNullOrEmpty(browserSessionId)) return null;
            var session = await platformSessions.FindValidSessionAsync(userId, browserSessionId, cancellationToken);
            if (session.IsFailure) return null;
            platformSessionId = session.Value;
        }
        else
        {
            activeSecurityStamp = string.IsNullOrEmpty(securityStamp)
                ? await signIn.GetSecurityStampAsync(userId, cancellationToken)
                : securityStamp;
        }

        return await BuildAsync(userId, access, requestedTenantId, scopes, sessionStartedAtUtc, platformSessionId,
            activeSecurityStamp, storedTenantRevision: null, cancellationToken);
    }

    private async Task<ClaimsPrincipal?> BuildAsync(Guid userId, Access access, Guid? requestedTenantId,
        ImmutableArray<string> scopes, DateTime? sessionStartedAtUtc, Guid? platformSessionId,
        string? securityStamp, int? storedTenantRevision, CancellationToken cancellationToken)
    {
        var selected = await service.GetActiveUserAsync(userId, access, requestedTenantId, cancellationToken);
        if (selected.IsFailure || !IsConsistent(selected.Value, userId, access))
        {
            return null;
        }

        var identity = new ClaimsIdentity(TokenValidationParameters.DefaultAuthenticationType,
            Claims.Name, Claims.Role);
        SetUserClaims(identity, selected.Value);
        identity.SetClaim(BrowserSessionKeys.StartedAtUtc,
            sessionStartedAtUtc is { } startedAtUtc ? BrowserSessionKeys.FormatStartedAtUtc(startedAtUtc) : null);
        identity.SetClaim(BrowserSessionKeys.PlatformSessionId, platformSessionId?.ToString("D", CultureInfo.InvariantCulture));
        if (!string.IsNullOrEmpty(securityStamp))
            identity.SetClaim(BrowserSessionKeys.SecurityStamp, securityStamp);
        if (access == Access.Business)
        {
            // Renovar conserva la guardada: lo que esa pantalla leyó sigue siendo de antes del traslado.
            var revision = storedTenantRevision
                ?? (await availability.GetAsync(selected.Value.TenantId!.Value, cancellationToken)).Revision;
            identity.SetClaim(TenantClaimTypes.TenantRevision, revision == 0 ? null : VersionWireFormatter.Format(revision));
        }
        identity.SetScopes(scopes);
        var resources = new List<string>();
        await foreach (var resource in scopeManager.ListResourcesAsync(scopes, cancellationToken))
        {
            resources.Add(resource);
        }
        identity.SetResources(resources);
        identity.SetDestinations(GetDestinations);
        return new ClaimsPrincipal(identity);
    }

    public async Task<ClaimsPrincipal?> RefreshAsync(ClaimsPrincipal stored, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(stored.GetClaim(Claims.Subject), CultureInfo.InvariantCulture, out var userId) ||
            !Enum.TryParse<Access>(stored.GetClaim(TenantClaimTypes.Access), true, out var access) ||
            !Enum.IsDefined(access))
        {
            return null;
        }

        var tenantClaim = stored.GetClaim(TenantClaimTypes.TenantId);
        Guid? tenantId = null;
        if (tenantClaim is not null)
        {
            if (!Guid.TryParse(tenantClaim, CultureInfo.InvariantCulture, out var parsedTenantId))
            {
                return null;
            }
            tenantId = parsedTenantId;
        }
        if ((access == Access.Platform) != (tenantId is null))
        {
            return null;
        }

        Guid? platformSessionId = null;
        string? securityStamp = null;
        if (access == Access.Platform)
        {
            // E9: el refresh conserva la sesión del segundo factor sólo mientras siga vigente con el mismo sello.
            if (!Guid.TryParse(stored.GetClaim(BrowserSessionKeys.PlatformSessionId), CultureInfo.InvariantCulture, out var sessionId)
                || (await platformSessions.CheckSessionAsync(userId, sessionId, cancellationToken)).IsFailure)
                return null;
            platformSessionId = sessionId;
        }
        else
        {
            securityStamp = stored.GetClaim(BrowserSessionKeys.SecurityStamp);
        }

        var principal = await BuildAsync(userId, access, tenantId, stored.GetScopes(),
            BrowserSessionKeys.ReadStartedAtUtc(stored.GetClaim(BrowserSessionKeys.StartedAtUtc)), platformSessionId,
            securityStamp, TenantClaimTypes.ReadTenantRevision(stored), cancellationToken);
        // ADR 0060: la versión anterior emite códigos y refresh tokens sin sello; mientras convivan valen sin comparar, y nunca
        // con el sello actual en lugar del que falta. Se vuelve obligatorio cuando venzan los grants sin sello: un despliegue
        // después de este, pasados RefreshTokenDays; la cadena sin sello que siga viva entonces vuelve a pedir el ingreso.
        if (principal is null || access == Access.Platform || string.IsNullOrEmpty(securityStamp))
            return principal;

        return string.Equals(securityStamp, await signIn.GetSecurityStampAsync(userId, cancellationToken), StringComparison.Ordinal)
            ? principal
            : null;
    }

    private static bool IsConsistent(ConnectUser user, Guid userId, Access access) =>
        user.Account.Id == userId && user.Access == access &&
        (access switch
        {
            Access.Consumer => user.TenantId is not null && user.TenantKind == TenantKind.Personal,
            Access.Business => user.TenantId is not null && user.TenantKind == TenantKind.Business,
            Access.Platform => user.TenantId is null && user.TenantKind is null,
            _ => false,
        });

    private static void SetUserClaims(ClaimsIdentity identity, ConnectUser user)
    {
        identity.SetClaim(Claims.Subject, user.Account.Id.ToString("D", CultureInfo.InvariantCulture));
        identity.SetClaim(Claims.Name, user.Account.DisplayName ?? user.Account.PrimaryEmail?.Value);
        identity.SetClaim(Claims.Email, user.Account.PrimaryEmail?.Value);
        identity.SetClaim(TenantClaimTypes.Access, user.Access.ToString().ToLowerInvariant());
        identity.SetClaim(TenantClaimTypes.TenantId, user.TenantId?.ToString("D", CultureInfo.InvariantCulture));
        identity.SetClaim(TenantClaimTypes.TenantKind, user.TenantKind?.ToString().ToLowerInvariant());
    }

    private static IEnumerable<string> GetDestinations(Claim claim) => claim.Type switch
    {
        Claims.Subject => [Destinations.AccessToken, Destinations.IdentityToken],
        BrowserSessionKeys.StartedAtUtc or BrowserSessionKeys.PlatformSessionId => [Destinations.AccessToken],
        Claims.Email when claim.Subject?.HasScope(Scopes.Email) == true =>
            [Destinations.AccessToken, Destinations.IdentityToken],
        Claims.Name when claim.Subject?.HasScope(Scopes.Profile) == true =>
            [Destinations.AccessToken, Destinations.IdentityToken],
        TenantClaimTypes.Access or TenantClaimTypes.TenantId or TenantClaimTypes.TenantKind or TenantClaimTypes.TenantRevision =>
            [Destinations.AccessToken, Destinations.IdentityToken],
        Claims.Name or Claims.Email =>
            [Destinations.AccessToken],
        _ => [],
    };
}

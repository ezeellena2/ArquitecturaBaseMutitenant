using System.Globalization;
using System.Net.Http.Headers;
using ArquitecturaBaseMultitenant.Api.Authentication;
using ArquitecturaBaseMultitenant.Api.Tenancy;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Domain.Users;
using OpenIddict.Abstractions;

namespace ArquitecturaBaseMultitenant.Api.Notifications;

/// <summary>
/// Quién abrió la conexión de avisos en vivo y con qué sesión. La conexión dura más que un pedido, así que con esto se vuelve a comprobar
/// antes de cada entrega.
/// </summary>
internal sealed record LiveNoticeViewer(Guid UserId, Access Access, Guid? TenantId, Guid? PlatformSessionId, Guid? TokenId,
    DateTimeOffset ExpiresAtUtc, int TenantRevision = 0)
{
    public IReadOnlyList<LiveNoticeAddress> Addresses => Access switch
    {
        Access.Platform => [LiveNoticeAddress.Platform, LiveNoticeAddress.User(UserId)],
        Access.Business when TenantId is { } tenant => [LiveNoticeAddress.Tenant(tenant), LiveNoticeAddress.User(UserId)],
        _ => [LiveNoticeAddress.User(UserId)],
    };

    public static LiveNoticeViewer? Read(HttpContext context, ICurrentUser user, ITenantContext tenant)
    {
        if (user.UserId is not { } userId || userId == Guid.Empty || user.Access is not { } access)
        {
            return null;
        }

        if (access == Access.Platform)
        {
            return user.PlatformSessionId is { } platformSessionId
                && context.Items[PlatformLiveNoticeSessionMiddleware.CookieExpiryKey] is DateTimeOffset expires
                ? new LiveNoticeViewer(userId, access, null, platformSessionId, null, expires)
                : null;
        }

        return AuthenticationHeaderValue.TryParse(context.Request.Headers.Authorization.ToString(), out var authorization)
            && string.Equals(authorization.Scheme, "Bearer", StringComparison.OrdinalIgnoreCase)
            && !string.IsNullOrEmpty(authorization.Parameter)
            && tenant.TenantId is { } tenantId
            && Guid.TryParse(context.User.GetTokenId(), CultureInfo.InvariantCulture, out var tokenId)
            && context.User.GetExpirationDate() is { } expiration
            ? new LiveNoticeViewer(userId, access, tenantId, null, tokenId, expiration, TenantClaimTypes.ReadTenantRevision(context.User))
            : null;
    }
}

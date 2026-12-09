using System.Globalization;
using System.Security.Claims;
using ArquitecturaBaseMultitenant.Api.Tenancy;
using ArquitecturaBaseMultitenant.Application.Configuration.Auth;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using Microsoft.AspNetCore.Authentication;

namespace ArquitecturaBaseMultitenant.Api.Authentication;

[AttributeUsage(AttributeTargets.Method)]
internal sealed class PlatformLiveNoticeSessionAttribute : Attribute;

/// <summary>La cookie de Plataforma autentica exclusivamente la ruta marcada de avisos en vivo.</summary>
internal sealed class PlatformLiveNoticeSessionMiddleware(RequestDelegate next)
{
    internal static readonly object CookieExpiryKey = new();

    public async Task InvokeAsync(HttpContext context, IPublicOrigin origin, IPlatformSessionService sessions)
    {
        // Conserva un bearer de otro acceso para que AccessFilter aplique el rechazo normal.
        if (context.User.Identity?.IsAuthenticated == true
            && !string.Equals(context.User.FindFirstValue(TenantClaimTypes.Access), "platform", StringComparison.OrdinalIgnoreCase))
        {
            await next(context);
            return;
        }

        context.User = new ClaimsPrincipal(new ClaimsIdentity());
        if (origin.Value is { } publicOrigin
            && string.Equals(context.Request.Host.Host, publicOrigin.Host, StringComparison.OrdinalIgnoreCase)
            && (!context.Request.Headers.TryGetValue("Origin", out var requestOrigin) || origin.IsSameOrigin(requestOrigin.ToString())))
        {
            var cookie = await context.AuthenticateAsync(BrowserSessionKeys.PlatformScheme);
            if (cookie.Succeeded && cookie.Principal is { } principal
                && Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), CultureInfo.InvariantCulture, out var userId)
                && cookie.Properties?.Items.TryGetValue(BrowserSessionKeys.CookieSessionId, out var sessionKey) == true
                && !string.IsNullOrEmpty(sessionKey))
            {
                var session = await sessions.FindValidSessionAsync(userId, sessionKey, context.RequestAborted);
                if (session.IsSuccess)
                {
                    var claims = new[]
                    {
                        new Claim(ClaimTypes.NameIdentifier, userId.ToString("D", CultureInfo.InvariantCulture)),
                        new Claim(TenantClaimTypes.Access, "platform"),
                        new Claim(BrowserSessionKeys.PlatformSessionId, session.Value.ToString("D", CultureInfo.InvariantCulture)),
                    };
                    context.User = new ClaimsPrincipal(new ClaimsIdentity(claims, BrowserSessionKeys.PlatformScheme));
                    context.Items[CookieExpiryKey] = cookie.Properties.ExpiresUtc;
                }
            }
        }

        await next(context);
    }
}

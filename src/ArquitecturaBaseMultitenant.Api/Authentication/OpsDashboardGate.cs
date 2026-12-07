using System.Globalization;
using System.Security.Claims;
using ArquitecturaBaseMultitenant.Application.Configuration.Auth;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using Hangfire.Dashboard;
using Microsoft.AspNetCore.Authentication;

namespace ArquitecturaBaseMultitenant.Api.Authentication;

/// <summary>
/// Compuerta del tablero operativo en <c>/ops/hangfire</c> (ADR 0076 §7): exige coincidencia exacta con el host del
/// origen público (<c>404</c> en cualquier otro), autentica la cookie exclusiva de Plataforma y su sesión vigente del
/// segundo factor (<c>302</c> a <c>/plataforma</c> si falta o venció), verifica <c>platform.audit.read</c> en vivo en
/// cada pedido (<c>404</c> sin él) y exige <c>Origin</c> exacto en métodos no seguros (<c>404</c>).
/// </summary>
public sealed class OpsDashboardGate(RequestDelegate next)
{
    internal static readonly object ApprovedItemKey = new();

    public async Task InvokeAsync(
        HttpContext context,
        IPublicOrigin publicOrigin,
        IPlatformSessionService platformSessions,
        IPlatformPermissionService permissions)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(publicOrigin);
        ArgumentNullException.ThrowIfNull(platformSessions);
        ArgumentNullException.ThrowIfNull(permissions);

        if (publicOrigin.Value is not { } origin
            || !string.Equals(context.Request.Host.Host, origin.Host, StringComparison.OrdinalIgnoreCase))
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        var session = await context.AuthenticateAsync(BrowserSessionKeys.PlatformScheme);
        var browserSessionId = session.Properties?.Items.TryGetValue(BrowserSessionKeys.CookieSessionId, out var activeSessionId) == true
            ? activeSessionId
            : null;
        var cookieSecurityStamp = session.Principal?.FindFirstValue(BrowserSessionKeys.SecurityStampClaimType);

        if (!session.Succeeded
            || string.IsNullOrEmpty(browserSessionId)
            || string.IsNullOrEmpty(cookieSecurityStamp)
            || !Guid.TryParse(session.Principal?.FindFirstValue(ClaimTypes.NameIdentifier), CultureInfo.InvariantCulture, out var userId)
            || (await platformSessions.FindValidSessionAsync(userId, browserSessionId, context.RequestAborted)).IsFailure)
        {
            context.Response.Redirect("/plataforma", permanent: false);
            return;
        }

        if (!await permissions.HasPermissionAsync(userId, PlatformPermissions.Audit.Read, context.RequestAborted))
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        if (!HttpMethods.IsGet(context.Request.Method)
            && !HttpMethods.IsHead(context.Request.Method)
            && !HasPublicOrigin(context.Request, origin))
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        context.Items[ApprovedItemKey] = true;
        await next(context);
    }

    private static bool HasPublicOrigin(HttpRequest request, Uri origin) =>
        Uri.TryCreate(request.Headers.Origin.ToString(), UriKind.Absolute, out var sent)
        && Uri.Compare(sent, origin, UriComponents.SchemeAndServer, UriFormat.Unescaped, StringComparison.OrdinalIgnoreCase) == 0;
}

/// <summary>
/// Filtro de autorización de Hangfire que aprueba únicamente los pedidos que ya superaron <see cref="OpsDashboardGate"/>.
/// </summary>
public sealed class OpsDashboardAuthorizationFilter : IDashboardAsyncAuthorizationFilter
{
    public Task<bool> AuthorizeAsync(DashboardContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var httpContext = context.GetHttpContext();
        var approved = httpContext.Items.TryGetValue(OpsDashboardGate.ApprovedItemKey, out var value) && value is true;
        return Task.FromResult(approved);
    }
}

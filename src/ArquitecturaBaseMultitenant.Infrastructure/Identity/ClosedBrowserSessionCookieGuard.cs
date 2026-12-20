using ArquitecturaBaseMultitenant.Application.Configuration.Auth;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Infrastructure.Identity;

/// <summary>
/// KAN-739: rechaza la cookie del navegador de una sesión cerrada con «Salir» al validarla, antes del sello de la cuenta y
/// de la renovación deslizante, en las dos cookies (pública y Plataforma). Sin esto, una copia retenida seguiría
/// renovándose por las rutas que la leen sin crear una autorización y sobreviviría a la poda del cierre. Una cookie sin
/// identificador de sesión (anterior a E9) sigue solo con el sello, como antes.
/// </summary>
internal sealed partial class ClosedBrowserSessionCookieGuard(
    IClosedBrowserSessionRepository closedSessions,
    ISecureTokenGenerator hashes,
    ILogger<ClosedBrowserSessionCookieGuard> logger)
{
    /// <summary>El evento <c>OnValidatePrincipal</c> de las dos cookies: primero el cierre, después la validación previa.</summary>
    public static async Task ValidatePrincipalAsync(CookieValidatePrincipalContext context,
        Func<CookieValidatePrincipalContext, Task> next)
    {
        var guard = context.HttpContext.RequestServices.GetRequiredService<ClosedBrowserSessionCookieGuard>();
        if (!await guard.RejectIfClosedAsync(context))
        {
            await next(context);
        }
    }

    private async Task<bool> RejectIfClosedAsync(CookieValidatePrincipalContext context)
    {
        if (!context.Properties.Items.TryGetValue(BrowserSessionKeys.CookieSessionId, out var sessionId)
            || string.IsNullOrEmpty(sessionId)
            || !await closedSessions.IsClosedAsync(hashes.Hash(sessionId), context.HttpContext.RequestAborted))
        {
            return false;
        }

        LogRejected(logger, context.Scheme.Name);
        context.RejectPrincipal();
        await context.HttpContext.SignOutAsync(context.Scheme.Name);
        return true;
    }

    // Solo el esquema: nunca el identificador de la sesión ni su hash.
    [LoggerMessage(Level = LogLevel.Information, Message = "Browser cookie of a closed session rejected for scheme {Scheme}")]
    private static partial void LogRejected(ILogger logger, string scheme);
}

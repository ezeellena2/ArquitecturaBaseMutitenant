using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;

/// <summary>La cuenta de la cookie de identidad que puso una respuesta, leída con las claves del host que la emitió.</summary>
internal static class SessionCookies
{
    internal static Guid UserId(IServiceProvider host, HttpResponseMessage response)
    {
        var options = host.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>()
            .Get(IdentityConstants.ApplicationScheme);
        var name = options.Cookie.Name!;
        var cookies = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var header in response.Headers.GetValues("Set-Cookie"))
        {
            var pair = header.Split(';', 2)[0].Split('=', 2);
            cookies[pair[0]] = Uri.UnescapeDataString(pair[1]);
        }
        var value = cookies[name];
        // El administrador de cookies parte las grandes en «nameC1», «nameC2»… y deja «chunks-N» en la principal.
        if (value.StartsWith("chunks-", StringComparison.Ordinal))
            value = string.Concat(Enumerable.Range(1, int.Parse(value["chunks-".Length..], CultureInfo.InvariantCulture))
                .Select(chunk => cookies[$"{name}C{chunk}"]));
        var ticket = options.TicketDataFormat.Unprotect(value);
        Assert.NotNull(ticket);
        var claimType = host.GetRequiredService<IOptions<IdentityOptions>>().Value.ClaimsIdentity.UserIdClaimType;
        return Guid.Parse(ticket.Principal.FindFirstValue(claimType)!, CultureInfo.InvariantCulture);
    }
}

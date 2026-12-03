using System.Globalization;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Configuration.Auth;

/// <summary>Centraliza la clave de sesión del navegador que vincula autenticación y revocación de tokens.</summary>
public static class BrowserSessionKeys
{
    public const string ApplicationScheme = "Identity.Application";
    public const string PlatformScheme = "Identity.Platform";
    public const string CookieSessionId = "mt_session_id";
    public const string StartedAtUtc = "session_started_at";
    public const string SecurityStampClaimType = "AspNet.Identity.SecurityStamp";
    public const string SecurityStamp = "security_stamp";

    /// <summary>La sesión de Plataforma del token (E9): la evidencia del segundo factor y de su prueba reciente.</summary>
    public const string PlatformSessionId = "platform_session";

    /// <summary>Devuelve el esquema de cookie del navegador que corresponde al acceso elegido (ADR 0044).</summary>
    public static string SchemeFor(Access access) =>
        access == Access.Platform ? PlatformScheme : ApplicationScheme;

    public static string FormatStartedAtUtc(DateTime instantUtc)
    {
        if (instantUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("The session instant must be UTC.", nameof(instantUtc));
        return JsonSerializer.Serialize(instantUtc).Trim('"');
    }

    public static DateTime? ReadStartedAtUtc(string? value) =>
        DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var instantUtc)
        && instantUtc.Kind == DateTimeKind.Utc ? instantUtc : null;
}

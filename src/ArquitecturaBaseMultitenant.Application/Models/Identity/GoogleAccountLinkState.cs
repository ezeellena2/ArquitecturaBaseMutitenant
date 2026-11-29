using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Models.Identity;

/// <summary>Identidad y acceso validados para iniciar el vínculo de Google en la cuenta actual.</summary>
public sealed record GoogleAccountLinkContext(Guid UserId, Access Access);

/// <summary>Propiedades del protocolo protegidas por el middleware OAuth, nunca recibidas del callback query.</summary>
public static class GoogleAccountLinkState
{
    public const string UserIdKey = "AccountLinkUserId";
    public const string AccessKey = "AccountLinkAccess";
    public const string CallbackPath = "/api/auth/external/callback";

    public static string FormatAccess(Access access) => access switch
    {
        Access.Consumer => "consumer",
        Access.Business => "business",
        Access.Platform => "platform",
        _ => throw new ArgumentOutOfRangeException(nameof(access)),
    };

    public static bool TryParseAccess(string? value, out Access access)
    {
        switch (value)
        {
            case "consumer": access = Access.Consumer; return true;
            case "business": access = Access.Business; return true;
            case "platform": access = Access.Platform; return true;
            default: access = default; return false;
        }
    }
}

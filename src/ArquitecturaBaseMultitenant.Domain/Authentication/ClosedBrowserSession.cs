using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.Authentication;

/// <summary>
/// KAN-739: la sesión de un navegador que cerró «Salir». Salir de una sola sesión conserva el sello de la cuenta (ADR 0044),
/// así que la cookie vieja sigue siendo válida para el esquema; este registro es lo que impide que otra pestaña, o una copia
/// de esa cookie, cree una autorización nueva con ella. Guarda solo el hash del identificador, hasta que vence la última
/// cookie que pudo salir con él. Ese plazo fijo alcanza porque la validación de la cookie rechaza una sesión cerrada antes
/// de la renovación deslizante: después de «Salir» ninguna copia se renueva, así que ninguna vive más que el registro.
/// </summary>
public sealed class ClosedBrowserSession : Entity
{
    /// <summary>Margen sobre la duración de la cookie: una renovación deslizante en vuelo al salir vence un poco después.</summary>
    public static readonly TimeSpan RenewalMargin = TimeSpan.FromDays(1);

    private ClosedBrowserSession() { }

    public string SessionIdHash { get; private set; } = string.Empty;
    public DateTime ClosedAtUtc { get; private set; }
    public DateTime KeepUntilUtc { get; private set; }

    public static ClosedBrowserSession Close(string sessionIdHash, DateTime nowUtc, TimeSpan cookieLifetime)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sessionIdHash);
        if (nowUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("The instant must be UTC.", nameof(nowUtc));
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(cookieLifetime, TimeSpan.Zero);
        return new ClosedBrowserSession
        {
            SessionIdHash = sessionIdHash,
            ClosedAtUtc = nowUtc,
            KeepUntilUtc = nowUtc + cookieLifetime + RenewalMargin,
        };
    }
}

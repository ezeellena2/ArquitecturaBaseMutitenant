namespace ArquitecturaBaseMultitenant.Domain.WhatsApp;

/// <summary>
/// Por qué no salió un mensaje (ADR 0066 §3): el código estable que guarda <c>FailureReason</c>, con su texto en es y en
/// (<c>Send.Failure.*</c> de WhatsAppTexts). No son respuestas HTTP. Reemplazan a <c>RecipientNotAllowed</c>,
/// <c>WindowExpired</c>, <c>Credentials</c> y <c>Permissions</c>; la migración de la B7 pasa los guardados.
/// </summary>
public static class WhatsAppSendFailures
{
    public const string NotAllowed = "WhatsApp.Send.NotAllowed";
    public const string WindowClosed = "WhatsApp.Send.WindowClosed";
    public const string Undeliverable = "WhatsApp.Send.Undeliverable";
    public const string RateLimited = "WhatsApp.Send.RateLimited";
    public const string MarketingLimit = "WhatsApp.Send.MarketingLimit";
    public const string TokenInvalid = "WhatsApp.Send.TokenInvalid";
    public const string PermissionMissing = "WhatsApp.Send.PermissionMissing";
    public const string Unavailable = "WhatsApp.Send.Unavailable";
    public const string Rejected = "WhatsApp.Send.Rejected";
    public const string ReadOnly = "WhatsApp.Send.ReadOnly";
    public const string PaymentRequired = "WhatsApp.Send.PaymentRequired";
    /// <summary>
    /// Meta aceptó el envío (200 con su wamid) y después avisó por el webhook un fallo temporal de entrega (KAN-15): no es que
    /// no nos pudimos comunicar con WhatsApp.
    /// </summary>
    public const string FailedAfterAccepted = "WhatsApp.Send.FailedAfterAccepted";
    /// <summary>
    /// La persona dejó de aceptar promociones con una plantilla Marketing del chat ya en la cola. Se frena antes de llamar a
    /// Meta. No está en <see cref="All"/>: no lo da el transporte.
    /// </summary>
    public const string ConsentWithdrawn = "WhatsApp.Send.ConsentWithdrawn";
    /// <summary>
    /// La plantilla de una difusión dejó de servir con el mensaje ya en la cola: Meta la pausó, la rechazó o la pasó a otra categoría. Se
    /// frena antes de llamar a Meta, que no recibió nada. No está en <see cref="All"/>: no lo da el transporte ni lo lleva un mensaje de
    /// un chat.
    /// </summary>
    public const string TemplateUnavailable = "WhatsApp.Send.TemplateUnavailable";

    /// <summary>Los motivos que da el transporte y el webhook, más los dos que ya se responden al enviar.</summary>
    public static IReadOnlyList<string> All { get; } =
        [NotAllowed, WindowClosed, Undeliverable, RateLimited, MarketingLimit, TokenInvalid, PermissionMissing, Unavailable, Rejected, ReadOnly, PaymentRequired,
            FailedAfterAccepted];

    /// <summary>
    /// Traduce un código de error de Meta a su motivo estable (<see cref="WhatsAppSendFailures"/>). Lo comparten las
    /// respuestas HTTP del cliente y los webhooks <c>status: failed</c>. Sin código conocido devuelve <c>null</c>.
    /// </summary>
    public static string? ForMetaError(int? code, bool serverError = false) => code switch
    {
        131030 => NotAllowed,
        131047 => WindowClosed,
        131026 => Undeliverable,
        131042 => PaymentRequired,
        131049 => MarketingLimit,
        4 or 80007 or 130429 or 131048 or 131056 => RateLimited,
        131057 => Unavailable,
        131000 or 131016 or 2 or 133004 when serverError => Unavailable,
        0 or 190 => TokenInvalid,
        3 or 10 or (>= 200 and <= 299) => PermissionMissing,
        _ => null,
    };

    /// <summary>
    /// Si un código de Meta es pasajero y se vuelve a intentar: los de límite («Throttling errors» de la Cloud API: 4, 80007, 130429,
    /// 131048 y 131056) y el mantenimiento temporal de la cuenta (131057); de un 5xx, además, los que Meta pide reintentar (131000,
    /// 131016, 2 y 133004). Lo comparten el envío de mensajes y la publicación de Flows, así el proveedor se clasifica igual en todo
    /// el módulo.
    /// </summary>
    public static bool IsTemporaryMetaError(int? code, bool serverError = false) =>
        code is 4 or 80007 or 130429 or 131048 or 131056 or 131057
        || (serverError && code is 131000 or 131016 or 2 or 133004);

    /// <summary>
    /// Motivo de un <c>status: failed</c> que llega por webhook (sin estado HTTP), siempre después de que Meta aceptó el envío.
    /// Los códigos temporales, que al enviar se reintentan y terminan en <see cref="Unavailable"/>, acá son
    /// <see cref="FailedAfterAccepted"/> (KAN-15).
    /// </summary>
    public static string ForWebhookError(int? code) => code switch
    {
        131000 or 131016 or 2 or 133004 or 131057 => FailedAfterAccepted,
        _ => ForMetaError(code, serverError: true) ?? Rejected,
    };
}

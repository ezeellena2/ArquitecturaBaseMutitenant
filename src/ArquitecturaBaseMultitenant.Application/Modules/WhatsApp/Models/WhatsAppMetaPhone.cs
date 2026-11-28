using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

/// <summary>
/// Cómo se lee un número que manda Meta: el <c>from</c> y el <c>to</c> del webhook, el <c>display_phone_number</c> de la Graph
/// API o el número del canal que se pega en la configuración. Llega sin «+» o con espacios y guiones, y queda en E.164 con
/// solo sus dígitos. Es la única pieza que lo hace: el número de una persona se valida además con <c>IPhoneNumberParser</c>.
/// </summary>
public static class WhatsAppMetaPhone
{
    /// <summary>El texto en E.164, para pasárselo al parser cuando el número es de una persona.</summary>
    public static string Normalize(string? raw) => "+" + string.Concat((raw ?? string.Empty).Where(char.IsAsciiDigit));

    /// <summary>El número del canal, que ya lo dio Meta: solo se controla la forma E.164.</summary>
    public static Result<PhoneNumber> Create(string? raw) => PhoneNumber.Create(Normalize(raw));
}

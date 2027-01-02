using System.Text.RegularExpressions;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>
/// Quita del texto libre las direcciones web, los correos, lo que sigue a una clave o un código y las secuencias largas
/// de dígitos. No hacen falta para ordenar el pedido. Reduce lo que sale, no garantiza que no quede ningún dato.
/// </summary>
internal static partial class HelpdeskClassificationTextPolicy
{
    private const string Hidden = "[…]";
    private const int TimeoutMilliseconds = 250;
    private const RegexOptions Options = RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.ExplicitCapture;

    internal static string Minimize(string text)
    {
        try
        {
            text = WebAddress().Replace(text, Hidden);
            text = Query().Replace(text, Hidden);
            text = Address().Replace(text, Hidden);
            text = Credential().Replace(text, "${label}" + Hidden);
            return LongNumber().Replace(text, Hidden);
        }
        catch (RegexMatchTimeoutException)
        {
            // Ante un texto armado para trabar la búsqueda, no sale nada de él.
            return Hidden;
        }
    }

    // Con esquema, con «www» o un dominio seguido de una ruta. La puntuación final es de la oración.
    [GeneratedRegex(@"(\b[a-z][a-z0-9+.-]{1,20}://|\bwww\.|\b(localhost|([\p{L}\p{N}-]{1,63}\.){1,8}[a-z]{2,24})(:\d{1,5})?[/?#])[^\s<>""]*(?<![.,;:!?)\]])",
        Options, TimeoutMilliseconds)]
    private static partial Regex WebAddress();

    // Una ruta suelta también puede llevar datos en la consulta.
    [GeneratedRegex(@"[?#&][\p{L}\p{N}_.\[\]-]{1,64}=[^\s<>""]*", Options, TimeoutMilliseconds)]
    private static partial Regex Query();

    [GeneratedRegex(@"[^\s@<>()\[\],;:]{1,64}@[^\s@<>()\[\],;:]{1,255}", Options, TimeoutMilliseconds)]
    private static partial Regex Address();

    // Lo que describe a la clave y no es la clave: «es incorrecta», «no es válido», «is wrong».
    private const string Ordinary = @"(?!(el|la|los|las|lo|un|una|de|del|que|qué|cual|cuál|mi|su|en|por|para|con|sin|y|o|no|ni|nunca|siempre|ya|solo|sólo|muy|demasiado|m[aá]s|menos|otr[ao]s?|mism[ao]s?|igual(es)?|distint[ao]s?|diferentes?|nuev[ao]s?|viej[ao]s?|anterior(es)?|cort[ao]s?|larg[ao]s?|d[eé]bil(es)?|segur[ao]s?|inseguras?|v[aá]lid[ao]s?|inv[aá]lid[ao]s?|correct[ao]s?|incorrect[ao]s?|err[oó]ne[ao]s?|equivocad[ao]s?|vencid[ao]s?|expirad[ao]s?|obligatori[ao]s?|requerid[ao]s?|necesari[ao]s?|a|an|the|my|not|never|always|too|very|same|different|new|old|wrong|right|correct|incorrect|invalid|valid|expired|required|missing|weak|short|long|being|from|for|to|in|of|and|or)[.,;:!?)]*(\s|$))";

    private const string Secret = @"(""[^""\r\n]{1,200}""|«[^»\r\n]{1,200}»|“[^”\r\n]{1,200}”|\S{1,512})";

    // «código» solo se completa con un uso de acceso: «código de error 500» o «código postal» describen el problema.
    private const string Label = @"(?<!\b(palabra|punto|tema|dato|factor|momento)s?\s)(?<![\p{L}\p{N}])(" +
        @"(contrase(ñ|n|n\u0303)as?|claves?|tokens?|passwords?|passcodes?|passwd|pwd|pins?|secretos?|secrets?|api[ _-]?keys?|otp|cvv|cvc)" +
        @"(\s(actual|temporal|provisori[ao]|anterior|nuev[ao]|viej[ao]))?(\s(de|del|para|of|for)(\s(la|el|mi|su|tu|los|las|my|the))?\s[\p{L}\p{N}-]{1,40})?" +
        @"|(c[oó]digos?|codes?)(\s(de|del|para)\s(verificaci[oó]n|acceso|ingreso|seguridad|confirmaci[oó]n|recuperaci[oó]n|activaci[oó]n|invitaci[oó]n|whatsapp|un\ssolo\suso))?)(?![\p{L}\p{N}])";

    // Con «es», «:» o «=» se oculta lo que sigue. Sin separador, solo si tiene algún número, como «PIN 1234».
    [GeneratedRegex(@"(?<label>" + Label + @"(\s{0,3}=\s{0,3}|(\s{0,3}:|\s(es|son|era|fue|is|are|was))(\s{0,3}:)?\s{0,3}(?>((el|la|the)\s)?)" + Ordinary
        + @"|\s(?=\S{4})(?=\S{0,60}\d))|\bbearer\s)" + Secret, Options, TimeoutMilliseconds)]
    private static partial Regex Credential();

    // Teléfonos, documentos, tarjetas y cuentas, con cualquier espacio o guion, también los que no se ven.
    [GeneratedRegex(@"\+?\d([\s\p{Zs}\p{Pd}\p{Cf}\u2212.()/]{0,3}\d){6,}", Options, TimeoutMilliseconds)]
    private static partial Regex LongNumber();
}

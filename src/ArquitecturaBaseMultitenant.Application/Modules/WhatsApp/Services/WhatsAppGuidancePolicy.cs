using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>Resuelve localmente el saludo aislado y el pedido directo. Las consultas compuestas conservan su turno.</summary>
internal static class WhatsAppGuidancePolicy
{
    internal static bool IsGreeting(string text) =>
        IdentifierNormalizer.FoldDiacritics(text, collapseWhitespace: true).Trim(' ', '¡', '!', '.', '¿', '?', ',') is
            "hola" or "buenas" or "buen dia" or "buenos dias" or "buenas tardes" or "buenas noches" or "hola buen dia"
            or "hi" or "hello" or "good morning" or "good afternoon" or "good evening";

    /// <summary>Un «sí» suelto, en cualquiera de sus formas. Con otra palabra al lado ya es un pedido.</summary>
    internal static bool IsAffirmation(string text) =>
        IdentifierNormalizer.FoldDiacritics(text, collapseWhitespace: true).Trim(' ', '¡', '!', '.', '¿', '?', ',') is
            "si" or "sii" or "sip" or "dale" or "si dale" or "dale si" or "si, dale" or "ok" or "okay" or "oka" or "listo" or "de una" or "perfecto"
            or "confirmo" or "confirmado" or "confirmar" or "mandalo" or "envialo" or "enviar" or "guardalo" or "hacelo" or "si por favor" or "si, por favor"
            or "yes" or "yep" or "sure" or "go ahead" or "do it" or "send it" or "confirm" or "yes please" or "yes, please";

    internal static bool IsCompound(string text) =>
        text.Contains(" y ", StringComparison.OrdinalIgnoreCase) || text.Contains(" and ", StringComparison.OrdinalIgnoreCase);
}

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
        Affirmations.Contains(IdentifierNormalizer.FoldDiacritics(text, collapseWhitespace: true).Trim(' ', '¡', '!', '.', '¿', '?', ','));

    private static readonly HashSet<string> Affirmations = new(StringComparer.Ordinal)
    {
        "si", "sii", "sip", "dale", "si dale", "dale si", "si, dale", "ok", "okay", "oka",
        "listo", "de una", "perfecto", "confirmo", "confirmado", "confirmar", "mandalo", "envialo", "enviar", "guardalo",
        "hacelo", "si por favor", "si, por favor", "yes", "yep", "sure", "go ahead", "do it", "send it", "confirm",
        "yes please", "yes, please",
    };

    internal static bool IsCompound(string text) =>
        text.Contains(" y ", StringComparison.OrdinalIgnoreCase) || text.Contains(" and ", StringComparison.OrdinalIgnoreCase);
}

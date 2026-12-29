using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>Resuelve localmente el saludo aislado y el pedido directo. Las consultas compuestas conservan su turno.</summary>
internal static class WhatsAppGuidancePolicy
{
    internal static bool IsGreeting(string text) =>
        IdentifierNormalizer.FoldDiacritics(text, collapseWhitespace: true).Trim(' ', '¡', '!', '.', '¿', '?', ',') is
            "hola" or "buenas" or "buen dia" or "buenos dias" or "buenas tardes" or "buenas noches" or "hola buen dia"
            or "hi" or "hello" or "good morning" or "good afternoon" or "good evening";

    internal static bool IsCompound(string text) =>
        text.Contains(" y ", StringComparison.OrdinalIgnoreCase) || text.Contains(" and ", StringComparison.OrdinalIgnoreCase);
}

using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Baja de promociones por mensaje completo entrante de un cliente externo (KAN-52), además del botón rápido de la plantilla.
/// Nunca se dispara dentro de un mensaje más largo ni sobre chats internos de empleados. Se compara sin mayúsculas, acentos ni
/// espacios de sobra, y sin los signos de los bordes («¡Baja!», «¿STOP?»).
/// </summary>
internal static class WhatsAppOptOutPolicy
{
    private static readonly string[] NormalizedPhrases =
    [
        "stop",
        "baja",
        "unsubscribe",
        "no recibir mas",
        "stop promotions",
    ];

    internal static bool IsOptOut(string? text, string? replyId)
    {
        if (replyId == BotButtons.Unsubscribe) return true;
        var normalized = IdentifierNormalizer.FoldDiacritics(text, collapseWhitespace: true).AsSpan();
        while (normalized.Length > 0 && IsEdge(normalized[0])) normalized = normalized[1..];
        while (normalized.Length > 0 && IsEdge(normalized[^1])) normalized = normalized[..^1];
        return normalized.Length > 0 && NormalizedPhrases.Contains(normalized.ToString(), StringComparer.Ordinal);
    }

    private static bool IsEdge(char character) => char.IsPunctuation(character) || char.IsWhiteSpace(character);
}

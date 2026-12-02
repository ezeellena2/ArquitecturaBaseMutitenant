using System.Globalization;
using System.Text;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Baja de promociones por mensaje completo entrante de un cliente externo (KAN-52), además del botón rápido de la plantilla.
/// Nunca se dispara dentro de un mensaje más largo ni sobre chats internos de empleados.
/// </summary>
internal static class WhatsAppOptOutPolicy
{
    private static readonly string[] NormalizedPhrases =
    [
        "STOP",
        "BAJA",
        "UNSUBSCRIBE",
        "NO RECIBIR MAS",
        "STOP PROMOTIONS",
    ];

    internal static bool IsOptOut(string? text, string? replyId)
    {
        if (replyId == BotButtons.Unsubscribe) return true;
        if (string.IsNullOrWhiteSpace(text)) return false;
        var normalized = Normalize(text);
        return normalized.Length > 0 && NormalizedPhrases.Contains(normalized, StringComparer.Ordinal);
    }

    private static string Normalize(string value)
    {
        var decomposed = value.Trim().Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        var previousSpace = false;
        foreach (var ch in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark) continue;
            if (char.IsWhiteSpace(ch))
            {
                if (builder.Length > 0 && !previousSpace) builder.Append(' ');
                previousSpace = true;
                continue;
            }
            previousSpace = false;
            builder.Append(char.ToUpperInvariant(ch));
        }
        return builder.ToString().TrimEnd('.', ',', '!', '?', ' ');
    }
}

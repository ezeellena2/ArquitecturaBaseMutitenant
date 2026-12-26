using System.Globalization;
using System.Text;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

/// <summary>
/// El ícono de una carpeta (E26, IW1-B): un único emoji Unicode de hasta 32 caracteres UTF-16. Sin valor propio se proyecta
/// <see cref="Folder"/> (<c>📁</c>).
/// </summary>
public static class FormIcon
{
    public const int MaxLength = 32;
    public const string Folder = "\U0001F4C1";

    /// <summary>Un único emoji: un solo elemento de texto almacenable que inicia con un pictograma o selector emoji.</summary>
    public static bool IsValid(string? icon)
    {
        if (string.IsNullOrEmpty(icon) || icon.Length > MaxLength || !IsStorable(icon)
            || StringInfo.GetNextTextElementLength(icon) != icon.Length) return false;
        var first = Rune.GetRuneAt(icon, 0);
        if (icon.Contains('\u20E3')) return first.IsAscii && (Rune.IsDigit(first) || first.Value is '#' or '*');

        var hasEmojiSelector = icon.Contains('\uFE0F');
        return first.Value switch
        {
            // ©, ®, ™ e ℹ también se escriben como texto: son un emoji solo con el selector.
            0x00A9 or 0x00AE or 0x2122 or 0x2139 => hasEmojiSelector,
            // ◽ y ◾ son símbolos matemáticos para Unicode, pero se dibujan como emoji sin el selector.
            0x25FD or 0x25FE => true,
            _ => Rune.GetUnicodeCategory(first) switch
            {
                UnicodeCategory.OtherSymbol => first.Value >= 0x2190,
                UnicodeCategory.MathSymbol or UnicodeCategory.OtherPunctuation or UnicodeCategory.DashPunctuation => hasEmojiSelector,
                _ => false,
            },
        };
    }

    public static bool IsStorable(string text)
    {
        for (var index = 0; index < text.Length;)
        {
            if (Rune.DecodeFromUtf16(text.AsSpan(index), out var rune, out var consumed) != System.Buffers.OperationStatus.Done)
                return false;
            if (Rune.GetUnicodeCategory(rune) == UnicodeCategory.Control) return false;
            index += consumed;
        }

        return true;
    }
}

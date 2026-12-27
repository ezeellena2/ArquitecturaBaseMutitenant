using System.Globalization;
using System.Text;

namespace ArquitecturaBaseMultitenant.Domain.Common;

/// <summary>
/// Normalizaciones de texto compartidas para identificadores técnicos, claves únicas y plegado de diacríticos:
/// <list type="bullet">
/// <item><see cref="ToAsciiIdentifier"/> arma un identificador ASCII en minúsculas separado por <c>_</c> o <c>-</c>;</item>
/// <item><see cref="NormalizeKey"/> arma una clave única estable en NFC y mayúsculas invariantes (roles, códigos, equipos);</item>
/// <item><see cref="NormalizeNameKey"/> hace lo mismo con los espacios internos colapsados (nombres de asistentes);</item>
/// <item><see cref="FoldDiacritics"/> quita marcas diacríticas en minúsculas invariantes (encabezados y comparaciones).</item>
/// </list>
/// </summary>
public static class IdentifierNormalizer
{
    /// <summary>
    /// Convierte <paramref name="value"/> a minúsculas ASCII (<c>[a-z0-9]</c>) separadas por <paramref name="separator"/>,
    /// sin diacríticos y sin separadores repetidos ni en los extremos. Devuelve vacío si no quedan letras ni dígitos ASCII.
    /// </summary>
    public static string ToAsciiIdentifier(string value, char separator = '_')
    {
        ArgumentNullException.ThrowIfNull(value);
        var builder = new StringBuilder(value.Length);
        foreach (var character in value.Trim().Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) == UnicodeCategory.NonSpacingMark) continue;
            var lower = char.ToLowerInvariant(character);
            if (char.IsAsciiLetterLower(lower) || char.IsAsciiDigit(lower)) builder.Append(lower);
            else if (builder.Length > 0 && builder[^1] != separator) builder.Append(separator);
        }

        return builder.ToString().Trim(separator);
    }

    /// <summary>
    /// Clave única estable sin distinguir mayúsculas ni forma Unicode (<c>FormD</c> vs <c>FormC</c>): recorta espacios,
    /// pasa a <c>FormC</c>, a mayúsculas invariantes y vuelve a <c>FormC</c>.
    /// </summary>
    public static string NormalizeKey(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        return value.Trim().Normalize(NormalizationForm.FormC).ToUpperInvariant().Normalize(NormalizationForm.FormC);
    }

    /// <summary>Recorta bordes y colapsa cualquier secuencia de espacios Unicode internos a un solo espacio ASCII.</summary>
    public static string CollapseWhitespace(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return string.Join(' ', value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>
    /// Clave única de un nombre visible: como <see cref="NormalizeKey"/>, pero con los espacios internos colapsados a uno, así
    /// «Delta Ventas» y «Delta  Ventas» chocan.
    /// </summary>
    public static string NormalizeNameKey(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        return NormalizeKey(CollapseWhitespace(value));
    }

    /// <summary>
    /// Quita diacríticos y pasa a minúsculas invariantes; con <paramref name="collapseWhitespace"/> colapsa espacios
    /// repetidos a uno solo (útil para reconocer encabezados de planillas).
    /// </summary>
    public static string FoldDiacritics(string? value, bool collapseWhitespace = false)
    {
        if (string.IsNullOrEmpty(value)) return string.Empty;
        var prepared = collapseWhitespace ? CollapseWhitespace(value) : value.Trim();
        var decomposed = prepared.Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        foreach (var character in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark)
                builder.Append(char.ToLowerInvariant(character));
        }

        return builder.ToString();
    }
}

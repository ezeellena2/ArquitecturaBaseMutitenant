using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// El formulario «Solo en la app» que nombra un pedido (decisión 302): las mismas palabras, o el nombre más corto dentro del otro si
/// tiene dos o más («cargar el pedido de prueba» nombra «Pedido de prueba»). Con varios no se elige ninguno.
/// </summary>
internal static class FormAppOnlyMatchPolicy
{
    // Artículos y preposiciones: nunca distinguen un nombre de otro.
    private static readonly HashSet<string> Ignored = new(StringComparer.Ordinal)
    {
        "de", "del", "la", "las", "el", "los", "lo", "un", "una", "unos", "unas", "a", "al", "y", "e", "o", "u", "para", "por", "en", "con",
        "the", "of", "for", "and", "an", "to", "in", "on", "with",
    };

    internal static FormAppOnlyNameRow? Find(string requested, IReadOnlyList<FormAppOnlyNameRow> forms)
    {
        var words = Words(requested);
        if (words.Count == 0) return null;
        return forms.Where(form => Matches(words, Words(form.Name))).Take(2).ToArray() is [var match] ? match : null;
    }

    private static bool Matches(HashSet<string> requested, HashSet<string> name) => name.Count > 0
        && (requested.SetEquals(name)
            || Math.Min(requested.Count, name.Count) >= 2 && (requested.IsSubsetOf(name) || name.IsSubsetOf(requested)));

    private static HashSet<string> Words(string text)
    {
        var folded = IdentifierNormalizer.FoldDiacritics(text).Select(character => char.IsLetterOrDigit(character) ? character : ' ');
        return string.Concat(folded).Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(word => !Ignored.Contains(word))
            .ToHashSet(StringComparer.Ordinal);
    }
}

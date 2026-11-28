using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Interfaces.ReferenceData;
using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Application.Common.Text;

/// <summary>
/// Normalización y carga multi-cultura de encabezados de planillas compartida entre módulos (Forms, WhatsApp): quita
/// diacríticos, pasa a minúsculas invariantes y colapsa espacios repetidos para reconocer una columna en cualquier cultura
/// habilitada del catálogo.
/// </summary>
internal static class SpreadsheetHeaderNormalizer
{
    public static string Normalize(string? value) => IdentifierNormalizer.FoldDiacritics(value, collapseWhitespace: true);

    public static async Task<IReadOnlyDictionary<TKey, HashSet<string>>> LoadWordsAsync<TKey>(
        ICultureCatalog cultures,
        IEnumerable<TKey> keys,
        Func<TKey, CultureProfile, string> readText,
        CancellationToken ct) where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(cultures);
        ArgumentNullException.ThrowIfNull(keys);
        ArgumentNullException.ThrowIfNull(readText);

        var words = keys.ToDictionary(key => key, _ => new HashSet<string>(StringComparer.Ordinal));
        var profiles = new CultureProfiles(cultures);
        foreach (var entry in (await cultures.ListAsync(ct)).Where(entry => entry.IsEnabled))
        {
            var profile = await profiles.LoadAsync(entry.Code, ct);
            foreach (var (key, values) in words)
                values.Add(Normalize(readText(key, profile)));
        }

        return words;
    }
}

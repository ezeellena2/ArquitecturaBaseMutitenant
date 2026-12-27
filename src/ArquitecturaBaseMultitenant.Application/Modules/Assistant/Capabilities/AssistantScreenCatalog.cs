using System.Globalization;
using System.Resources;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Capabilities;

/// <summary>
/// Catálogo en vivo de las pantallas declaradas por áreas y módulos: busca por clave o por acceso y dirección del front,
/// dando prioridad a la ruta escrita entera sobre los segmentos con parámetros y a una ruta con parámetro de consulta.
/// </summary>
internal sealed class AssistantScreenCatalog
{
    private readonly IReadOnlyList<AssistantScreenEntry> _entries;
    private readonly Dictionary<string, AssistantScreenEntry> _byKey;

    public AssistantScreenCatalog(IEnumerable<IAssistantScreenSource> sources)
    {
        ArgumentNullException.ThrowIfNull(sources);
        _entries = [.. sources.SelectMany(source => source.Screens.Select(screen =>
            new AssistantScreenEntry(screen, source.Texts, ParsedRoute.Parse(screen.Route))))];
        _byKey = _entries.ToDictionary(entry => entry.Screen.Key, StringComparer.Ordinal);
    }

    internal IReadOnlyList<AssistantScreenEntry> All => _entries;

    internal AssistantScreenEntry? FindByKey(string key) =>
        _byKey.TryGetValue(key, out var entry) ? entry : null;

    internal AssistantScreenEntry? FindByKey(Access access, string key) =>
        _byKey.TryGetValue(key, out var entry) && entry.Screen.Access == access ? entry : null;

    /// <summary>
    /// Busca la pantalla que coincide con <paramref name="access"/> y <paramref name="route"/> (camino y consulta opcional).
    /// Entre dos coincidencias gana la que exige un parámetro de consulta presente y, en los segmentos, la escrita literal antes
    /// que un parámetro como <c>{id}</c>.
    /// </summary>
    internal AssistantScreenMatch? Match(Access access, string route)
    {
        if (string.IsNullOrWhiteSpace(route)) return null;
        var (path, query) = SplitRoute(route);
        var segments = SplitSegments(path);
        AssistantScreenMatch? best = null;
        var bestScore = (-1, -1);

        foreach (var entry in _entries)
        {
            if (entry.Screen.Access != access) continue;
            if (!TryMatch(entry.Route, segments, query, out var id, out var parentId, out var score)) continue;
            if (score.CompareTo(bestScore) > 0)
            {
                bestScore = score;
                best = new AssistantScreenMatch(entry.Screen, entry.Texts, id, parentId);
            }
        }

        return best;
    }

    internal static string DisplayName(AssistantScreenEntry entry, CultureInfo culture) =>
        entry.Texts.GetString($"Screen.{entry.Screen.Key}.Name", culture) ?? entry.Screen.Key;

    internal static IReadOnlyList<string> SuggestedQuestions(AssistantScreenEntry entry, CultureInfo culture)
    {
        var list = new List<string>(3);
        for (var i = 1; i <= 3; i++)
        {
            var text = entry.Texts.GetString($"Screen.{entry.Screen.Key}.Ask.{i}", culture);
            if (!string.IsNullOrWhiteSpace(text)) list.Add(text);
        }
        return list;
    }

    private static bool TryMatch(ParsedRoute pattern, string[] segments, Dictionary<string, string> query,
        out string? id, out string? parentId, out (int HasQuery, int LiteralSegments) score)
    {
        id = null;
        parentId = null;
        score = default;
        if (pattern.Segments.Length != segments.Length) return false;

        var literals = 0;
        for (var i = 0; i < segments.Length; i++)
        {
            var expected = pattern.Segments[i];
            if (IsPlaceholder(expected, out var placeholder))
            {
                AssignPlaceholder(placeholder, segments[i], ref id, ref parentId);
            }
            else if (string.Equals(expected, segments[i], StringComparison.OrdinalIgnoreCase))
            {
                literals++;
            }
            else
            {
                return false;
            }
        }

        if (pattern.QueryKey is { } queryKey)
        {
            if (!query.TryGetValue(queryKey, out var value) || string.IsNullOrWhiteSpace(value)) return false;
            AssignPlaceholder(pattern.QueryPlaceholder!, value, ref id, ref parentId);
            score = (1, literals);
            return true;
        }

        score = (0, literals);
        return true;
    }

    private static void AssignPlaceholder(string name, string rawValue, ref string? id, ref string? parentId)
    {
        var value = Uri.UnescapeDataString(rawValue);
        if (string.Equals(name, "parentId", StringComparison.Ordinal))
            parentId = value;
        else
            id = value;
    }

    private static bool IsPlaceholder(string segment, out string name)
    {
        if (segment.Length >= 3 && segment[0] == '{' && segment[^1] == '}')
        {
            name = segment[1..^1];
            return true;
        }
        name = string.Empty;
        return false;
    }

    private static (string Path, Dictionary<string, string> Query) SplitRoute(string raw)
    {
        var hash = raw.IndexOf('#', StringComparison.Ordinal);
        var clean = hash >= 0 ? raw[..hash] : raw;
        var question = clean.IndexOf('?', StringComparison.Ordinal);
        if (question < 0) return (clean, new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase));

        var query = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var pair in clean[(question + 1)..].Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var equals = pair.IndexOf('=', StringComparison.Ordinal);
            if (equals <= 0) continue;
            var key = Uri.UnescapeDataString(pair[..equals]);
            var value = Uri.UnescapeDataString(pair[(equals + 1)..]);
            if (!string.IsNullOrWhiteSpace(value)) query[key] = value;
        }
        return (clean[..question], query);
    }

    private static string[] SplitSegments(string path) =>
        path.Split('/', StringSplitOptions.RemoveEmptyEntries);

    internal sealed record AssistantScreenEntry(AssistantScreen Screen, ResourceManager Texts, ParsedRoute Route);

    internal sealed record ParsedRoute(string[] Segments, string? QueryKey, string? QueryPlaceholder)
    {
        internal static ParsedRoute Parse(string template)
        {
            var question = template.IndexOf('?', StringComparison.Ordinal);
            if (question < 0) return new(SplitSegments(template), null, null);
            var queryPart = template[(question + 1)..];
            var equals = queryPart.IndexOf('=', StringComparison.Ordinal);
            if (equals <= 0 || !IsPlaceholder(queryPart[(equals + 1)..], out var placeholder))
                throw new InvalidOperationException($"Invalid query parameter in screen route '{template}'.");
            return new(SplitSegments(template[..question]), queryPart[..equals], placeholder);
        }
    }
}

/// <summary>La pantalla hallada para una dirección del front y los identificadores extraídos de su ruta o consulta.</summary>
internal sealed record AssistantScreenMatch(AssistantScreen Screen, ResourceManager Texts, string? Id, string? ParentId);

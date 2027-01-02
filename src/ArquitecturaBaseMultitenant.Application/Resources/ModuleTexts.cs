using System.Globalization;
using System.Resources;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;

namespace ArquitecturaBaseMultitenant.Application.Resources;

/// <summary>Busca los textos en el módulo que declaró la clave. La cultura se elige en cada consulta, también fuera de HTTP.</summary>
public sealed class ModuleTexts(IEnumerable<IFeatureDefinitionContributor> contributors)
{
    private readonly Dictionary<string, ResourceManager> resources = contributors
        .SelectMany(source => source.Definitions.Select(definition => (definition.Key, source.Texts)))
        .ToDictionary(item => item.Key, item => item.Texts, StringComparer.Ordinal);

    public string Name(string key, CultureInfo culture) => Find(key, "Name", culture) ?? key;

    public string Description(string key, CultureInfo culture) => Find(key, "Description", culture) ?? string.Empty;

    public string WhenOff(string key, CultureInfo culture) => Find(key, "WhenOff", culture) ?? string.Empty;

    /// <summary>El nombre de un tope, o null si su módulo no lo muestra.</summary>
    public string? LimitName(string limitKey, CultureInfo culture) => FindLimit(limitKey, "Name", culture);

    public string LimitUnit(string limitKey, CultureInfo culture) => FindLimit(limitKey, "Unit", culture) ?? string.Empty;

    private string? FindLimit(string limitKey, string suffix, CultureInfo culture)
    {
        ArgumentException.ThrowIfNullOrEmpty(limitKey);
        ArgumentNullException.ThrowIfNull(culture);
        var separator = limitKey.LastIndexOf('.');
        return separator <= 0 ? null
            : resources.GetValueOrDefault(limitKey[..separator])?.GetString($"Limit.{limitKey}.{suffix}", culture);
    }

    private string? Find(string key, string suffix, CultureInfo culture)
    {
        ArgumentNullException.ThrowIfNull(culture);
        return resources.GetValueOrDefault(key)?.GetString($"Module.{key}.{suffix}", culture);
    }
}

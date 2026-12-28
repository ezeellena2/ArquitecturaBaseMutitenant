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

    private string? Find(string key, string suffix, CultureInfo culture)
    {
        ArgumentNullException.ThrowIfNull(culture);
        return resources.GetValueOrDefault(key)?.GetString($"Module.{key}.{suffix}", culture);
    }
}

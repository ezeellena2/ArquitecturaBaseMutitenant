using System.Globalization;
using System.Resources;

namespace ArquitecturaBaseMultitenant.Application.Resources;

/// <summary>
/// Recursos en español e inglés para las capacidades y pantallas declaradas por las áreas del núcleo que no tienen su propio
/// archivo de recursos (<c>Screen.&lt;clave&gt;.Name</c>, <c>.Ask.1</c>–<c>.3</c> y <c>Read.&lt;clave&gt;@&lt;versión&gt;.*</c>).
/// </summary>
public static class CapabilityTexts
{
    public static ResourceManager ResourceManager { get; } =
        new("ArquitecturaBaseMultitenant.Application.Resources.Capabilities", typeof(CapabilityTexts).Assembly);

    public static string? Find(string key, CultureInfo culture) => ResourceManager.GetString(key, culture);

    public static string Get(string key, CultureInfo culture) => Find(key, culture)
        ?? throw new InvalidOperationException($"Capability resource {key} is missing.");
}

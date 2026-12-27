using System.Globalization;
using System.Resources;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;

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

    public static string ReadDescriptionKey(ReadCapability capability) =>
        $"Read.{capability.Key}@{capability.Version.ToString(CultureInfo.InvariantCulture)}.Description";

    public static string ReadSubjectKey(ReadCapability capability) =>
        $"Read.{capability.Key}@{capability.Version.ToString(CultureInfo.InvariantCulture)}.Subject";

    public static string ReadExampleKey(ReadCapability capability) =>
        $"Read.{capability.Key}@{capability.Version.ToString(CultureInfo.InvariantCulture)}.Example";

    public static string ReadParameterKey(ReadCapability capability, string parameter) =>
        $"Read.{capability.Key}@{capability.Version.ToString(CultureInfo.InvariantCulture)}.Param.{parameter}";

    public static string ReadDescription(IReadCapabilitySource source, ReadCapability capability, CultureInfo culture) =>
        Required(source.Texts, ReadDescriptionKey(capability), culture);

    public static string ReadSubject(IReadCapabilitySource source, ReadCapability capability, CultureInfo culture) =>
        Required(source.Texts, ReadSubjectKey(capability), culture);

    public static string ReadExample(IReadCapabilitySource source, ReadCapability capability, CultureInfo culture) =>
        Required(source.Texts, ReadExampleKey(capability), culture);

    public static string? ReadParameterDescription(ResourceManager texts, ReadCapability capability, string parameter, CultureInfo culture) =>
        texts.GetString(ReadParameterKey(capability, parameter), culture);

    private static string Required(ResourceManager texts, string key, CultureInfo culture) =>
        texts.GetString(key, culture) ?? throw new InvalidOperationException($"Capability resource {key} is missing.");
}

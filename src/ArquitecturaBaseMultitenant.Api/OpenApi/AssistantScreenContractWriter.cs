using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;

namespace ArquitecturaBaseMultitenant.Api.OpenApi;

/// <summary>
/// Publica las pantallas declaradas para el ícono del Asistente en <c>docs/contracts/assistant-screens.json</c>: el exportador
/// de OpenAPI del build lo escribe junto al ensamblado de la Api y <c>CopyVersionedOpenApi</c> lo copia para que el front
/// genere su mapa de rutas y preguntas sugeridas con <c>npm run contracts</c>.
/// </summary>
internal static class AssistantScreenContractWriter
{
    internal const string FileName = "assistant-screens.json";

    private static readonly CultureInfo Spanish = CultureInfo.InvariantCulture;
    private static readonly CultureInfo English = CultureInfo.GetCultureInfo("en");

    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        NewLine = "\n",
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) },
    };

    /// <summary>Cada pantalla con su clave, acceso, ruta, módulos, permisos, tipo de registro, temas de ayuda y textos es/en.</summary>
    internal static string Render(IEnumerable<IAssistantScreenSource> sources) => JsonSerializer.Serialize(new
    {
        screens = sources.SelectMany(source => source.Screens.Select(screen => (Screen: screen, source.Texts)))
            .OrderBy(item => item.Screen.Key, StringComparer.Ordinal)
            .Select(item => Project(item.Screen, item.Texts)),
    }, Options) + "\n";

    internal static void Write(IServiceCollection services, string directory)
    {
        var sources = services.Where(descriptor => descriptor.ServiceType == typeof(IAssistantScreenSource))
            .Select(descriptor => descriptor.ImplementationType
                ?? throw new InvalidOperationException("A screen source must be registered by its type."))
            .Select(type => (IAssistantScreenSource)(Activator.CreateInstance(type, nonPublic: true)
                ?? throw new InvalidOperationException($"Could not instantiate screen source {type.Name}.")))
            .ToArray();
        File.WriteAllText(Path.Combine(directory, FileName), Render(sources));
    }

    private static object Project(AssistantScreen screen, System.Resources.ResourceManager texts) => new
    {
        screen.Key,
        screen.Access,
        screen.Route,
        screen.Module,
        alsoRequires = screen.AlsoRequires.Count > 0 ? screen.AlsoRequires : null,
        screen.Permissions,
        screen.AnyOfPermissions,
        record = screen.Record is { } record ? new { record.Type, record.RequiredPermission } : null,
        helpTopics = screen.HelpTopics.Count > 0 ? screen.HelpTopics : null,
        texts = new
        {
            es = TextsOf(screen.Key, texts, Spanish),
            en = TextsOf(screen.Key, texts, English),
        },
    };

    private static object TextsOf(string key, System.Resources.ResourceManager texts, CultureInfo culture)
    {
        var name = texts.GetString($"Screen.{key}.Name", culture)
            ?? throw new InvalidOperationException($"Missing Screen.{key}.Name in {culture.Name}.");
        var asks = new List<string>(3);
        for (var i = 1; i <= 3; i++)
        {
            var ask = texts.GetString($"Screen.{key}.Ask.{i}", culture);
            if (!string.IsNullOrWhiteSpace(ask)) asks.Add(ask);
        }
        return new { name, asks };
    }
}

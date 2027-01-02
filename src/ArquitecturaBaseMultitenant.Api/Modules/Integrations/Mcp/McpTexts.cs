using System.Globalization;
using System.Resources;

namespace ArquitecturaBaseMultitenant.Api.Modules.Integrations.Mcp;

/// <summary>Los textos del servidor MCP, en el idioma del pedido.</summary>
internal static class McpTexts
{
    private static readonly ResourceManager Texts = new(typeof(McpTexts));

    /// <summary>Un texto con un solo dato ya escrito, como el nombre de la acción o una dirección.</summary>
    internal static string With(string key, string value) => Get(key).Replace("{0}", value, StringComparison.Ordinal);

    internal static string Get(string key) => Texts.GetString(key, CultureInfo.CurrentUICulture) ?? key;
}

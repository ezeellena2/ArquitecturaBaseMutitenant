using System.Globalization;
using System.Resources;

namespace ArquitecturaBaseMultitenant.Api.Modules.Integrations.Mcp;

internal static class McpTexts
{
    private static readonly ResourceManager Texts = new(typeof(McpTexts));

    internal static string Get(string key) => Texts.GetString(key, CultureInfo.CurrentUICulture) ?? key;
}

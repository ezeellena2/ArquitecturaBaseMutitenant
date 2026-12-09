using System.Globalization;
using System.Resources;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Localization;

namespace ArquitecturaBaseMultitenant.Application.Modules.Integrations.Resources;

public static class IntegrationsTexts
{
    private static readonly ResourceManager Resources = new(
        "ArquitecturaBaseMultitenant.Application.Modules.Integrations.Resources.IntegrationsTexts", typeof(IntegrationsTexts).Assembly);

    internal static string? Find(string key, CultureInfo culture) => Resources.GetString(key, culture);

    public static string Get(string key, CultureInfo culture) => Find(key, culture)
        ?? throw new InvalidOperationException($"Integrations resource {key} is missing.");
}

internal sealed class IntegrationErrorTextSource : IErrorTextSource
{
    public string? Find(string code, CultureInfo culture) => IntegrationsTexts.Find(code, culture);
}

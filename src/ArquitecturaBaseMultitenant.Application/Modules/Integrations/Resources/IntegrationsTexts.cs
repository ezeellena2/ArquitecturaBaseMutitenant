using System.Globalization;
using System.Resources;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Localization;

namespace ArquitecturaBaseMultitenant.Application.Modules.Integrations.Resources;

/// <summary>Acceso tipado a los textos localizados del módulo Integraciones y su proveedor de mensajes de error.</summary>
public static class IntegrationsTexts
{
    public static ResourceManager ResourceManager { get; } = new(
        "ArquitecturaBaseMultitenant.Application.Modules.Integrations.Resources.IntegrationsTexts", typeof(IntegrationsTexts).Assembly);

    internal static string? Find(string key, CultureInfo culture) => ResourceManager.GetString(key, culture);

    public static string Get(string key, CultureInfo culture) => Find(key, culture)
        ?? throw new InvalidOperationException($"Integrations resource {key} is missing.");
}

/// <summary>Expone los mensajes de error localizados del módulo Integraciones al traductor común de errores.</summary>
internal sealed class IntegrationErrorTextSource : IErrorTextSource
{
    public string? Find(string code, CultureInfo culture) => IntegrationsTexts.Find(code, culture);
}

using System.Globalization;
using System.Resources;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Localization;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Resources;

/// <summary>Traducciones de Soporte que se retiran junto con el módulo.</summary>
public static class HelpdeskTexts
{
    public static ResourceManager ResourceManager { get; } = new(typeof(HelpdeskTexts));

    public static string Get(string key, CultureInfo culture) => ResourceManager.GetString(key, culture)
        ?? throw new InvalidOperationException($"Helpdesk resource {key} is missing.");
}

/// <summary>Aporta los errores del pedido y de la señal al traductor común.</summary>
internal sealed class HelpdeskErrorTextSource : IErrorTextSource
{
    public string? Find(string code, CultureInfo culture) => HelpdeskTexts.ResourceManager.GetString(code, culture);
}

/// <summary>Traduce el nombre de la entidad en el historial sin incluir el contenido del pedido.</summary>
internal sealed class HelpdeskAuditTextSource : IAuditTextSource
{
    public string? Find(string key, CultureInfo culture) => HelpdeskTexts.ResourceManager.GetString(key, culture);
}

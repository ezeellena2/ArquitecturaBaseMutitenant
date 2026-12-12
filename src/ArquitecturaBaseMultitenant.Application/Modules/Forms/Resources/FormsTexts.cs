using System.Globalization;
using System.Resources;
using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Localization;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Resources;

public static class FormsTexts
{
    /// <summary>Los textos del módulo; los datasets de reporte del módulo los nombran (<c>ReportDatasetDefinition.Texts</c>).</summary>
    public static ResourceManager ResourceManager { get; } = new("ArquitecturaBaseMultitenant.Application.Modules.Forms.Resources.FormsTexts", typeof(FormsTexts).Assembly);
    public static string Get(string key) => ResourceManager.GetString(key, CultureInfo.CurrentUICulture)
        ?? throw new InvalidOperationException($"Forms resource {key} is missing.");

    /// <summary>Texto en una cultura del catálogo, con su caída: los encabezados de la planilla en cada cultura habilitada.</summary>
    public static string Get(string key, CultureProfile profile) =>
        Find(key, profile) ?? throw new InvalidOperationException($"Forms resource {key} is missing.");

    /// <summary>Lo mismo, o <c>null</c> si la clave no existe: un valor que esta versión todavía no conoce, como un canal nuevo (E15).</summary>
    public static string? Find(string key, CultureProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        foreach (var language in profile.ResourceLanguages)
            if (ResourceManager.GetResourceSet(CultureInfo.GetCultureInfo(language), true, false)?.GetString(key) is { } value) return value;
        return ResourceManager.GetString(key, CultureInfo.InvariantCulture);
    }
}

internal sealed class FormsErrorTextSource : IErrorTextSource
{
    public string? Find(string code, CultureInfo culture) => FormsTexts.ResourceManager.GetString(code, culture);
}

internal sealed class FormsAuditTextSource : IAuditTextSource
{
    public string? Find(string key, CultureInfo culture) => FormsTexts.ResourceManager.GetString(key, culture);
}

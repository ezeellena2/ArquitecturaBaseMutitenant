using System.Globalization;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Resources;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

/// <summary>El alta global se construye sin acceder al diagnóstico, a la cuenta ni a la organización.</summary>
public sealed class HelpdeskPlatformIncidentDraft
{
    internal HelpdeskPlatformIncidentDraft(HelpdeskIncidentTarget target)
    {
        if (!target.IsValid || !target.IsPlatform) throw new ArgumentException("Invalid platform incident.", nameof(target));
        Reference = target.Reference;
    }

    public string Reference { get; }
    public string Summary { get; } = HelpdeskTexts.Get("Helpdesk.PlatformIncident", CultureInfo.CurrentUICulture);
}

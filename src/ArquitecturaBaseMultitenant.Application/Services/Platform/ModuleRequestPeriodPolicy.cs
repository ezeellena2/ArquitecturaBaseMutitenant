using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Time;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Settings;

namespace ArquitecturaBaseMultitenant.Application.Services.Platform;

/// <summary>Verifica el último día civil y devuelve la zona de la organización para comunicar la decisión.</summary>
internal sealed class ModuleRequestPeriodPolicy(ITenantSettingsRepository settings, ITimeZoneService zones, DisplayFormatter formatter)
{
    internal async Task<Result<string>> CheckEndAsync(DateOnly? expiresOn, bool wasOn, DateOnly? end, DateTime nowUtc, CancellationToken ct)
    {
        var preferences = await settings.GetCurrentAsync(ct);
        if (preferences is null) return SettingsErrors.TenantNotFound;
        var zone = preferences.DefaultTimeZoneId;
        if (expiresOn is not { } day) return zone;
        if (zones.GetDayRangeUtc(day, zone).EndUtc <= nowUtc) return ModuleRequestErrors.ExpiryInPast;
        if (!wasOn) return zone;
        if (end is null) return ModuleRequestErrors.AlreadyOn;
        if (day >= end.Value) return zone;
        var format = await formatter.CreateForCurrentCultureAsync(zone, ct);
        return ModuleRequestErrors.ExpiryShortens(ValidationTexts.ModuleExpiryShortens(formatter.FormatDate(end.Value, format)));
    }
}

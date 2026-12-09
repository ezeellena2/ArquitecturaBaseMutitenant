using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.ReferenceData;
using ArquitecturaBaseMultitenant.Application.Services.Auth;
using ArquitecturaBaseMultitenant.Domain.Settings;

namespace ArquitecturaBaseMultitenant.Application.Services.Invitations;

/// <summary>Elige preferencias desde la organización y catálogos; nunca prepara un espacio Personal.</summary>
internal sealed class InvitationIdentityDefaultsResolver(ITenantSettingsReader settings, UserCultureResolver cultures,
    ICountryCatalog countries, ITimeZoneCatalog timeZones)
{
    internal async Task<(string Culture, string TimeZoneId)> ReadAsync(CancellationToken ct)
    {
        var organization = await settings.FindCurrentAsync(ct);
        var profile = await cultures.ResolveAsync(null, organization?.DefaultCulture, ct);
        var timeZoneId = await ZoneAsync(profile, organization?.DefaultTimeZoneId, ct);
        return (profile.Entry.Code, timeZoneId);
    }

    internal async Task<(CultureProfile Profile, string TimeZoneId)> ReadDeliveryAsync(TenantSettings? preparedSettings,
        string? inviterCulture, string? inviterTimeZoneId, CancellationToken ct)
    {
        var organization = preparedSettings is null ? await settings.FindCurrentAsync(ct) : null;
        var profile = await cultures.ResolveAsync(null,
            preparedSettings?.DefaultCulture ?? organization?.DefaultCulture ?? inviterCulture, ct);
        return (profile, preparedSettings?.DefaultTimeZoneId ?? organization?.DefaultTimeZoneId
            ?? inviterTimeZoneId ?? await ZoneAsync(profile, null, ct));
    }

    private async Task<string> ZoneAsync(CultureProfile profile, string? preferred, CancellationToken ct)
    {
        var zone = preferred is null ? null : await timeZones.FindAsync(preferred, ct);
        if (zone is not { IsEnabled: true })
        {
            var country = await countries.FindAsync(profile.Entry.CountryCode, ct);
            zone = country?.DefaultTimeZoneId is { } fallback ? await timeZones.FindAsync(fallback, ct) : null;
        }
        if (zone is not { IsEnabled: true }) throw new InvalidOperationException("The invitation culture requires an enabled time zone.");
        return zone.Id;
    }
}

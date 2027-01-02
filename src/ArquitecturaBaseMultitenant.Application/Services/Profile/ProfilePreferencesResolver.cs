using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.ReferenceData;
using ArquitecturaBaseMultitenant.Application.Models.Branding;

namespace ArquitecturaBaseMultitenant.Application.Services.Profile;

/// <summary>Resuelve moneda, país y marca empresarial desde una sola lectura autorizada de preferencias y sus catálogos.</summary>
internal sealed class ProfilePreferencesResolver(ITenantSettingsReader settings, ICultureCatalog cultures,
    ICountryCatalog countries, IOrganizationBrandReader brands)
{
    internal async Task<(string? CurrencyCode, string? OrganizationCountryCode, OrganizationBrandSummary? OrganizationBrand)>
        ResolveAsync(string cultureCode, bool mayReadTenantSettings, bool mayReadOrganizationCountry,
            bool accountActive, CancellationToken cancellationToken)
    {
        var tenantSettings = mayReadTenantSettings
            ? await settings.FindCurrentAsync(cancellationToken) : null;
        var culture = await cultures.FindAsync(cultureCode, cancellationToken);
        var country = culture is null
            ? null : await countries.FindAsync(culture.CountryCode, cancellationToken);
        var organizationCulture = !mayReadOrganizationCountry || tenantSettings is null ? null
            : string.Equals(tenantSettings.DefaultCulture, cultureCode, StringComparison.OrdinalIgnoreCase)
                ? culture : await cultures.FindAsync(tenantSettings.DefaultCulture, cancellationToken);
        var brand = mayReadOrganizationCountry && accountActive
            ? await brands.FindCurrentAsync(cancellationToken) : null;
        return (tenantSettings?.DefaultCurrency ?? country?.DefaultCurrencyCode, organizationCulture?.CountryCode,
            brand is null ? null : new OrganizationBrandSummary(brand.Version, brand.Colors, brand.Font)
            {
                Logo = brand.Logo,
                Icon = brand.Icon,
            });
    }
}

using ArquitecturaBaseMultitenant.Application.Interfaces.ReferenceData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// El costo estimado de mandar una plantilla (decisión 9 de la E11): la tarifa vigente de Meta del país de cada número y de
/// la categoría, sumada y redondeada a los decimales de la moneda. El país que se informa es el de la mayoría; sin números
/// (o si no se reconoce), el primero que habilita WhatsApp. Un número cuyo país no tiene tarifa, o la tiene en otra moneda,
/// se estima con la del país habilitado: cuenta igual que en la cantidad de destinatarios y en la difusión.
/// </summary>
internal sealed class WhatsAppCostResolver(IWhatsAppRateReader rates, ICurrencyCatalog currencies, IWhatsAppChannelSettings settings,
    WhatsAppSettingsResolver configuration, TimeProvider clock)
{
    internal async Task<WhatsAppCostEstimate> EstimateAsync(IReadOnlyCollection<string> waIds, WhatsAppTemplateCategory category, CancellationToken ct)
    {
        var pricing = Pricing(category);
        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        var resolved = await ResolveFallbackAsync(pricing, today, ct);
        if (resolved is null)
            return new WhatsAppCostEstimate(null, null, false);

        var (fallback, unit, usedTableFallback) = resolved.Value;
        var isApproximate = usedTableFallback;
        var countries = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var waId in waIds)
        {
            var detected = settings.CountryOf(waId);
            if (detected is null)
                isApproximate = true;
            var country = detected ?? fallback;
            countries[country] = countries.GetValueOrDefault(country) + 1;
        }

        var total = 0m;
        foreach (var (country, count) in countries)
        {
            var price = country == fallback ? unit : await rates.FindAsync(country, pricing, today, ct);
            if (price is null || price.Currency != unit.Currency)
            {
                isApproximate = true;
                total += unit.Amount * count;
            }
            else
            {
                total += price.Amount * count;
            }
        }
        var shown = countries.Count == 0 ? fallback
            : countries.OrderByDescending(pair => pair.Value).ThenBy(pair => pair.Key, StringComparer.Ordinal).First().Key;
        return new WhatsAppCostEstimate(await RoundAsync(new Money(total, unit.Currency), ct), shown, isApproximate);
    }

    /// <summary>Lo que cuesta un mensaje a ese número (o, sin número, en el país habilitado).</summary>
    internal async Task<WhatsAppUnitCost> UnitAsync(string? waId, WhatsAppTemplateCategory category, CancellationToken ct)
    {
        if (waId is null)
            return await FallbackUnitAsync(category, ct);

        var estimate = await EstimateAsync([waId], category, ct);
        return new WhatsAppUnitCost(estimate.Cost, estimate.IsApproximate);
    }

    private async Task<WhatsAppUnitCost> FallbackUnitAsync(WhatsAppTemplateCategory category, CancellationToken ct)
    {
        var resolved = await ResolveFallbackAsync(Pricing(category), DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime), ct);
        if (resolved is null)
            return new WhatsAppUnitCost(null, false);

        return new WhatsAppUnitCost(await RoundAsync(resolved.Value.Unit, ct), resolved.Value.UsedTableFallback);
    }

    /// <summary>
    /// Primer país habilitado que tenga tarifa vigente en la tabla de Meta; si ninguno la tiene (por una configuración previa),
    /// toma la primera tarifa vigente disponible para no romper las pantallas con 500, o null si no hay tarifas vigentes.
    /// </summary>
    private async Task<(string Country, Money Unit, bool UsedTableFallback)?> ResolveFallbackAsync(WhatsAppPricingCategory pricing, DateOnly today, CancellationToken ct)
    {
        var allowed = await configuration.AllowedCountriesAsync(ct);
        foreach (var country in allowed)
            if (await rates.FindAsync(country, pricing, today, ct) is { } price)
                return (country, price, false);

        if (await rates.FindFallbackAsync(pricing, today, ct) is { } fallback)
            return (fallback.CountryCode, fallback.Price, true);

        return null;
    }

    private async Task<Money> RoundAsync(Money money, CancellationToken ct) =>
        (await currencies.FindAsync(money.Currency.Value, ct))?.MinorUnits is { } minorUnits ? money.Round(minorUnits) : money;

    private static WhatsAppPricingCategory Pricing(WhatsAppTemplateCategory category) => category switch
    {
        WhatsAppTemplateCategory.Marketing => WhatsAppPricingCategory.Marketing,
        WhatsAppTemplateCategory.Authentication => WhatsAppPricingCategory.Authentication,
        _ => WhatsAppPricingCategory.Utility,
    };
}

internal sealed record WhatsAppUnitCost(Money? Cost, bool IsApproximate);

internal sealed record WhatsAppCostEstimate(Money? Cost, string? Country, bool IsApproximate);

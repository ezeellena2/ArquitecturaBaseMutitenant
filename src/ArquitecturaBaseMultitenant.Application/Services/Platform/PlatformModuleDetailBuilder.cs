using System.Globalization;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Application.Services.Features;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Services.Platform;

/// <summary>Arma la ficha de un módulo con una página de su serie de precios y los topes que se pueden incluir en el próximo.</summary>
internal sealed class PlatformModuleDetailBuilder(ModuleTexts texts, IModulePriceReader prices, ModulePriceResolver catalog,
    ModuleOfferBuilder offers, ModuleLimitResolver limits)
{
    internal async Task<Result<PlatformModuleDetailResponse>> BuildAsync(FeatureDefinition module, ListModulePricesRequest request, CancellationToken ct)
    {
        var current = await catalog.ReadAsync(module.Key, ct);
        if (current.IsFailure) return current.Error;
        var window = current.Value.Window;
        var history = await prices.ListHistoryAsync(module.Key, request, ct);
        var culture = CultureInfo.CurrentUICulture;
        return new PlatformModuleDetailResponse(module.Key, texts.Name(module.Key, culture), texts.Description(module.Key, culture),
            offers.Price(current.Value.Current), offers.Price(current.Value.Next), ModuleCalendarPolicy.BillingCurrency!,
            window.EarliestStartsOn, window.TimeZoneId, window.NoticeDays, await RangesAsync(module.Key, ct),
            history.Map(row => new ModulePriceHistoryResponse(offers.Price(row.Price)!, row.Reason, row.PublishedAtUtc,
                row.PublishedBy is { } id ? new ModuleRequestActor(id, row.PublishedByName) : null)));
    }

    private async Task<IReadOnlyList<ModuleLimitRangeResponse>> RangesAsync(string module, CancellationToken ct)
    {
        var maximums = await limits.ResolveManyAsync(limits.KeysOf(module), null, ct);
        return [.. offers.Limits(maximums.Values).Select(limit =>
            new ModuleLimitRangeResponse(limit.Key, limit.Name, limit.Unit, limits.FindForModule(module, limit.Key)!.Minimum, limit.Value))];
    }
}

using System.Globalization;
using ArquitecturaBaseMultitenant.Application.Models.Features;
using ArquitecturaBaseMultitenant.Application.Resources;

namespace ArquitecturaBaseMultitenant.Application.Services.Features;

/// <summary>
/// Pone nombre y unidad a los topes y arma el precio que ven la organización y Plataforma. Un tope sin nombre en su módulo es interno: no
/// se muestra, aunque siga rigiendo.
/// </summary>
internal sealed class ModuleOfferBuilder(ModuleTexts texts)
{
    internal ModulePriceResponse? Price(ModulePublishedPriceRow? row) => row is null ? null
        : new ModulePriceResponse(row.Price.Id, row.Price.Amount, row.Price.StartsOn, row.Price.StartsAtUtc, row.TimeZoneId, row.NoticeDays,
            row.NoticeDueAtUtc, Limits(row.Price.Limits));

    internal IReadOnlyList<ModuleLimitResponse> Limits(IEnumerable<ModuleLimitCeiling> limits) =>
        [.. limits.Select(limit => Describe(limit.Key, new ModuleLimitValue(limit.Count, limit.Amount))).OfType<ModuleLimitResponse>()];

    internal ModuleLimitResponse? Describe(string key, ModuleLimitValue value) =>
        texts.LimitName(key, CultureInfo.CurrentUICulture) is { } name
            ? new ModuleLimitResponse(key, name, texts.LimitUnit(key, CultureInfo.CurrentUICulture), value) : null;
}

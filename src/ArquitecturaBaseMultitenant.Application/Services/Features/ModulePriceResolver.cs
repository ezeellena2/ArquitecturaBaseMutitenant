using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Features;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Application.Services.Features;

/// <summary>Una sola lectura de los plazos y del par de precios vigentes alrededor del mismo instante del catálogo.</summary>
internal sealed class ModulePriceResolver(IModulePriceReader reader, ModuleCalendarPolicy calendar, TimeProvider clock)
{
    internal async Task<Result<ModulePriceCatalogRow>> ReadAsync(string key, CancellationToken ct)
    {
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var snapshot = await reader.ReadAsync(key, nowUtc, ct);
        var terms = snapshot.Terms;
        if (!ModuleTermsRow.InRange(terms.TrialDays) || !ModuleTermsRow.InRange(terms.NoticeDays))
            throw Invariant.Broken("Invalid module terms.");

        var currency = CurrencyCode.Create(ModuleCalendarPolicy.BillingCurrency);
        if (currency.IsFailure) throw Invariant.Broken("Unknown module billing currency.");
        var candidates = new[] { snapshot.Current?.Price, snapshot.Next?.Price }.OfType<ModulePriceRow>().ToArray();
        var pair = ModulePricePolicy.Select(key, candidates, currency.Value, nowUtc);
        if (pair.Current != snapshot.Current?.Price || pair.Next != snapshot.Next?.Price)
            throw Invariant.Broken("Misplaced module price revision.");

        var window = await calendar.PriceWindowAtAsync(terms.NoticeDays, nowUtc, ct);
        if (window.IsFailure) return window.Error;
        return new ModulePriceCatalogRow(terms, window.Value, snapshot.Current, snapshot.Next);
    }
}

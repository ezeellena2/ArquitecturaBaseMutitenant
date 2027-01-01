using System.Collections.Immutable;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.ReferenceData;
using ArquitecturaBaseMultitenant.Application.Models.Features;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Application.Services.Features;

/// <summary>Dentro de la transacción autorizada, relee los plazos y agrega una versión sin tocar contratos anteriores.</summary>
internal sealed class ModulePriceWriter(IModulePriceRepository repository, ModuleCalendarPolicy calendar,
    ModuleLimitResolver resolver, ICurrencyCatalog currencies)
{
    internal async Task<Result<Guid>> PublishAsync(FeatureDefinition module, Money amount, DateOnly startsOn,
        ImmutableArray<ModuleLimitCeiling> limits, string reason, CancellationToken ct)
    {
        if (!module.Supports(TenantKind.Business)) return TenantFeatureErrors.NotFound;
        if (string.IsNullOrWhiteSpace(reason) || reason.Length > 500 || limits.IsDefault
            || amount.Currency.Value != ModuleCalendarPolicy.BillingCurrency
            || amount.Amount is <= 0 or >= 10_000_000_000_000_000m
            || await currencies.FindAsync(amount.Currency.Value, ct) is not { IsEnabled: true, MinorUnits: int minorUnits }
            || minorUnits < 0 || amount.Round(Math.Min(minorUnits, 2)).Amount != amount.Amount)
            return ModulePriceErrors.Invalid;

        var terms = await repository.LockTermsAsync(ct);
        if (await repository.ExistsAsync(module.Key, startsOn, ct)) return ModulePriceErrors.Duplicate;
        if (!ModuleTermsRow.InRange(terms.NoticeDays) || !await LimitsFitAsync(module.Key, limits, ct))
            return ModulePriceErrors.Invalid;

        var schedule = await calendar.ScheduleAsync(startsOn, terms.NoticeDays, ct);
        if (schedule.IsFailure) return ModulePriceErrors.Invalid;
        var dates = schedule.Value;
        var price = new ModulePriceRow(Guid.CreateVersion7(), module.Key, amount, startsOn, dates.StartsAtUtc, limits);
        repository.Add(new ModulePublishedPriceRow(price, dates.TimeZoneId, dates.NoticeDays, dates.NoticeDueAtUtc,
            terms.Version), reason.Trim());
        return price.Id;
    }

    internal async Task<Result> ChangeTermsAsync(int trialDays, int noticeDays, uint version, string reason, CancellationToken ct)
    {
        if (!ModuleTermsRow.InRange(trialDays) || !ModuleTermsRow.InRange(noticeDays)
            || string.IsNullOrWhiteSpace(reason) || reason.Length > 500)
            return RequestErrors.InvalidRequest;

        var current = await repository.LockTermsAsync(ct);
        if (current.Version != version) return RequestErrors.ConcurrencyConflict;
        repository.UpdateTerms(trialDays, noticeDays, version, reason.Trim());
        return Result.Success();
    }

    private async Task<bool> LimitsFitAsync(string key, ImmutableArray<ModuleLimitCeiling> proposed, CancellationToken ct)
    {
        var definitions = new Dictionary<string, ModuleLimitDefinition>(StringComparer.Ordinal);
        foreach (var item in proposed)
        {
            if (item.Default is not null || resolver.FindForModule(key, item.Key) is not { } definition
                || !definitions.TryAdd(item.Key, definition))
                return false;
        }

        var maxima = await resolver.ResolveManyAsync(definitions.Keys, null, ct);
        foreach (var item in proposed)
        {
            var maximum = maxima[item.Key];
            if (item is { Count: { } count, Amount: null } && maximum.Count is { } cap
                && count >= definitions[item.Key].Minimum && count <= cap) continue;
            if (item is { Count: null, Amount: { } amount } && maximum.Amount is { } budget
                && amount.Currency.Equals(budget.Currency) && amount.Amount >= 0 && amount.Amount <= budget.Amount) continue;
            return false;
        }
        return true;
    }
}

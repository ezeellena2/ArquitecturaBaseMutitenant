using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Models.Features;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Readers;

/// <summary>El valor de un tope es un entero o un importe con su propia moneda, independiente de la del abono.</summary>
internal static class ModulePriceMapping
{
    internal static ModulePrice ToEntity(ModulePublishedPriceRow published, string reason)
    {
        var price = published.Price;
        var limits = JsonSerializer.Serialize(price.Limits.Select(limit => new
        {
            key = limit.Key,
            value = limit.Amount is { } money
                ? (object)new { amount = money.Amount, currency = money.Currency.Value }
                : limit.Count ?? throw new InvalidOperationException("Missing module limit."),
        }));
        return ModulePrice.Create(price.Id, price.FeatureKey, price.Amount, price.StartsOn, published.TimeZoneId,
            price.StartsAtUtc, limits, published.NoticeDays, published.NoticeDueAtUtc, published.TermsRevision, reason);
    }

    internal sealed record StoredPrice(Guid Id, string FeatureKey, decimal Amount, string Currency,
        DateOnly StartsOn, DateTime StartsAtUtc, string Limits, string TimeZoneId, int NoticeDays,
        DateTime NoticeDueAtUtc, uint TermsRevision);

    internal static IQueryable<StoredPrice> Project(IQueryable<ModulePrice> prices) =>
        prices.Select(row => new StoredPrice(row.Id, row.FeatureKey, row.Amount, row.Currency,
            row.StartsOn, row.StartsAtUtc, row.Limits, row.TimeZoneId, row.NoticeDays, row.NoticeDueAtUtc, row.TermsRevision));

    internal static ModulePublishedPriceRow ToRow(StoredPrice row)
    {
        using var limits = JsonDocument.Parse(row.Limits);
        var amount = new Money(row.Amount, CurrencyCode.Create(row.Currency).Value);
        var price = new ModulePriceRow(row.Id, row.FeatureKey, amount, row.StartsOn, row.StartsAtUtc,
            [.. limits.RootElement.EnumerateArray().Select(ReadLimit)]);
        return new(price, row.TimeZoneId, row.NoticeDays, row.NoticeDueAtUtc, row.TermsRevision);
    }

    private static ModuleLimitCeiling ReadLimit(JsonElement item)
    {
        var key = item.GetProperty("key").GetString() ?? throw new InvalidOperationException("Missing module limit key.");
        var value = item.GetProperty("value");
        if (value.ValueKind == JsonValueKind.Number) return new(key, value.GetInt32(), null);
        var currency = CurrencyCode.Create(value.GetProperty("currency").GetString()).Value;
        return new(key, null, new Money(value.GetProperty("amount").GetDecimal(), currency));
    }
}

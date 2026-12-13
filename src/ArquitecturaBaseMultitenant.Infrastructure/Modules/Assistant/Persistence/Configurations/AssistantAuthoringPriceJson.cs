using System.Text.Json;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant.Persistence.Configurations;

/// <summary>Snapshot privado del checkpoint. Se carga por operación y valida la misma divisa de la reserva antes de escribir.</summary>
internal static class AssistantAuthoringPriceJson
{
    private sealed record Rates(decimal Input, decimal Output, decimal CacheWrite5Minutes, decimal CacheWrite1Hour, decimal CacheRead);

    private sealed record CheckpointPrice(Guid ModelId, string ProviderModelId, string Revision, string Currency,
        Rates Standard, int? LongPromptThreshold, Rates? Long);

    internal static string Write(AssistantPriceSnapshot price)
    {
        var standard = new Rates(price.Input.Amount, price.Output.Amount, price.CacheWrite5Minutes.Amount, price.CacheWrite1Hour.Amount, price.CacheRead.Amount);
        var longer = price.LongPromptThreshold is null ? null : new Rates(price.LongInput!.Amount, price.LongOutput!.Amount,
            price.LongCacheWrite5Minutes!.Amount, price.LongCacheWrite1Hour!.Amount, price.LongCacheRead!.Amount);
        return JsonSerializer.Serialize(new CheckpointPrice(price.ModelId, price.ProviderModelId, price.Revision,
            price.Input.Currency.Value, standard, price.LongPromptThreshold, longer));
    }

    internal static AssistantPriceSnapshot Read(string json)
    {
        var price = JsonSerializer.Deserialize<CheckpointPrice>(json) ?? throw new JsonException("The authoring price is missing.");
        var currency = CurrencyCode.Create(price.Currency);
        if (currency.IsFailure) throw new JsonException("The authoring currency is invalid.");
        Money Amount(decimal value) => new(value, currency.Value);
        var rate = price.Standard;
        var longer = price.Long;
        return AssistantPriceSnapshot.Create(price.ModelId, price.ProviderModelId, price.Revision, Amount(rate.Input), Amount(rate.Output),
            Amount(rate.CacheWrite5Minutes), Amount(rate.CacheWrite1Hour), Amount(rate.CacheRead), price.LongPromptThreshold,
            longer is null ? null : Amount(longer.Input), longer is null ? null : Amount(longer.Output),
            longer is null ? null : Amount(longer.CacheWrite5Minutes), longer is null ? null : Amount(longer.CacheWrite1Hour),
            longer is null ? null : Amount(longer.CacheRead));
    }
}

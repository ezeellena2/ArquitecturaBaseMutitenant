using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant.Persistence.Configurations;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Assistant;

public sealed class AssistantAuthoringPriceJsonTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Both_tariff_tiers_round_trip_with_the_same_model_revision_and_currency(bool includeLong)
    {
        var usd = CurrencyCode.Create("USD").Value;
        var price = AssistantPriceSnapshot.Create(Guid.CreateVersion7(), "qualified", "revision", new(1.25m, usd), new(2.50m, usd),
            new(3.75m, usd), new(4.12m, usd), new(5.23m, usd), includeLong ? 12000 : null,
            includeLong ? new Money(6.34m, usd) : null, includeLong ? new Money(7.45m, usd) : null,
            includeLong ? new Money(8.56m, usd) : null, includeLong ? new Money(9.67m, usd) : null,
            includeLong ? new Money(10.78m, usd) : null);

        var restored = AssistantAuthoringPriceJson.Read(AssistantAuthoringPriceJson.Write(price));

        Assert.Equal(price.ModelId, restored.ModelId);
        Assert.Equal(price.ProviderModelId, restored.ProviderModelId);
        Assert.Equal(price.Revision, restored.Revision);
        Assert.Equal(price.BillingCurrency, restored.BillingCurrency);
        Assert.Equal(price.Input, restored.Input);
        Assert.Equal(price.Output, restored.Output);
        Assert.Equal(price.CacheWrite5Minutes, restored.CacheWrite5Minutes);
        Assert.Equal(price.CacheWrite1Hour, restored.CacheWrite1Hour);
        Assert.Equal(price.CacheRead, restored.CacheRead);
        Assert.Equal(price.LongPromptThreshold, restored.LongPromptThreshold);
        Assert.Equal(price.LongInput, restored.LongInput);
        Assert.Equal(price.LongOutput, restored.LongOutput);
        Assert.Equal(price.LongCacheWrite5Minutes, restored.LongCacheWrite5Minutes);
        Assert.Equal(price.LongCacheWrite1Hour, restored.LongCacheWrite1Hour);
        Assert.Equal(price.LongCacheRead, restored.LongCacheRead);
    }
}

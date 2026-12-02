using ArquitecturaBaseMultitenant.Application.Interfaces.ReferenceData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.WhatsApp;

public sealed class WhatsAppCostResolverTests
{
    private static readonly CurrencyCode Usd = CurrencyCode.Create("USD").Value;
    private static readonly CurrencyCode Eur = CurrencyCode.Create("EUR").Value;

    [Fact]
    public async Task A_number_without_its_own_rate_is_estimated_with_the_allowed_country_rate()
    {
        var rates = new Rates(("AR", new Money(0.0618m, Usd)));
        var estimate = await Resolver(rates).EstimateAsync(["+5493415550001", "+5493415550002", "+59899000001"], WhatsAppTemplateCategory.Marketing, CancellationToken.None);
        // Antes, el número de Uruguay (sin tarifa) sumaba cero aunque contaba como destinatario.
        Assert.Equal(new Money(0.19m, Usd), estimate.Cost);
        Assert.Equal("AR", estimate.Country);
        Assert.True(estimate.IsApproximate);
    }

    [Fact]
    public async Task A_rate_in_another_currency_is_estimated_with_the_allowed_country_rate()
    {
        var rates = new Rates(("AR", new Money(0.0618m, Usd)), ("UY", new Money(0.5m, Eur)));
        var estimate = await Resolver(rates).EstimateAsync(["+5493415550001", "+59899000001"], WhatsAppTemplateCategory.Marketing, CancellationToken.None);
        Assert.Equal(new Money(0.12m, Usd), estimate.Cost);
        Assert.True(estimate.IsApproximate);
    }

    [Fact]
    public async Task A_country_with_its_own_rate_uses_it()
    {
        var rates = new Rates(("AR", new Money(0.0618m, Usd)), ("UY", new Money(0.1m, Usd)));
        var estimate = await Resolver(rates).EstimateAsync(["+5493415550001", "+59899000001", "+59899000002"], WhatsAppTemplateCategory.Marketing, CancellationToken.None);
        Assert.Equal(new Money(0.26m, Usd), estimate.Cost);
        Assert.Equal("UY", estimate.Country);
        Assert.False(estimate.IsApproximate);
    }

    [Fact]
    public async Task An_unknown_phone_country_marks_the_estimate_as_approximate()
    {
        var rates = new Rates(("AR", new Money(0.0618m, Usd)));
        var estimate = await Resolver(rates).EstimateAsync(["+5493415550001", "+14155550101"], WhatsAppTemplateCategory.Marketing, CancellationToken.None);
        Assert.Equal(new Money(0.12m, Usd), estimate.Cost);
        Assert.Equal("AR", estimate.Country);
        Assert.True(estimate.IsApproximate);
    }

    [Fact]
    public async Task When_the_first_allowed_country_has_no_rate_uses_the_next_allowed_country_with_a_rate()
    {
        var ct = TestContext.Current.CancellationToken;
        var rates = new Rates(("AR", new Money(0.0618m, Usd)));
        var resolver = Resolver(rates, new WhatsAppPlatformSettingsRow(["AD", "AR"], 90, 3650, 1));

        var estimate = await resolver.EstimateAsync(["+59899000001"], WhatsAppTemplateCategory.Marketing, ct);
        var exact = await resolver.EstimateAsync(["+5493415550001"], WhatsAppTemplateCategory.Marketing, ct);
        var unit = await resolver.UnitAsync(null, WhatsAppTemplateCategory.Marketing, ct);

        Assert.Equal(new Money(0.06m, Usd), estimate.Cost);
        Assert.Equal("UY", estimate.Country);
        Assert.True(estimate.IsApproximate);
        Assert.False(exact.IsApproximate);
        Assert.Equal(new Money(0.06m, Usd), unit.Cost);
        Assert.False(unit.IsApproximate);
    }

    [Fact]
    public async Task When_no_allowed_country_has_a_rate_falls_back_to_the_rate_table_without_throwing()
    {
        var ct = TestContext.Current.CancellationToken;
        var rates = new Rates(("AR", new Money(0.0618m, Usd)));
        var resolver = Resolver(rates, new WhatsAppPlatformSettingsRow(["UY"], 90, 3650, 1));

        var estimate = await resolver.EstimateAsync(["+59899000001"], WhatsAppTemplateCategory.Marketing, ct);
        var empty = await resolver.EstimateAsync([], WhatsAppTemplateCategory.Marketing, ct);
        var unit = await resolver.UnitAsync(null, WhatsAppTemplateCategory.Marketing, ct);
        var unitByNumber = await resolver.UnitAsync("+5493415550001", WhatsAppTemplateCategory.Marketing, ct);

        Assert.Equal(new Money(0.06m, Usd), estimate.Cost);
        Assert.Equal("UY", estimate.Country);
        Assert.True(estimate.IsApproximate);
        Assert.Equal(new Money(0m, Usd), empty.Cost);
        Assert.Equal("AR", empty.Country);
        Assert.True(empty.IsApproximate);
        Assert.Equal(new Money(0.06m, Usd), unit.Cost);
        Assert.True(unit.IsApproximate);
        Assert.True(unitByNumber.IsApproximate);
    }

    [Fact]
    public async Task When_no_rates_exist_at_all_returns_null_cost_without_throwing()
    {
        var ct = TestContext.Current.CancellationToken;
        var emptyRates = new Rates();
        foreach (var platform in new[] { new WhatsAppPlatformSettingsRow([], 90, 3650, 1), new WhatsAppPlatformSettingsRow(["AR"], 90, 3650, 1) })
        {
            var resolver = Resolver(emptyRates, platform);
            var estimate = await resolver.EstimateAsync(["+5493415550001"], WhatsAppTemplateCategory.Marketing, ct);
            var unitFallback = await resolver.UnitAsync(null, WhatsAppTemplateCategory.Marketing, ct);
            var unitByNumber = await resolver.UnitAsync("+5493415550001", WhatsAppTemplateCategory.Marketing, ct);

            Assert.Null(estimate.Cost);
            Assert.Null(estimate.Country);
            Assert.False(estimate.IsApproximate);
            Assert.Null(unitFallback.Cost);
            Assert.False(unitFallback.IsApproximate);
            Assert.Null(unitByNumber.Cost);
            Assert.False(unitByNumber.IsApproximate);
        }
    }

    private static WhatsAppCostResolver Resolver(Rates rates) =>
        Resolver(rates, null);

    private static WhatsAppCostResolver Resolver(Rates rates, WhatsAppPlatformSettingsRow? platform)
    {
        var settings = new Settings();
        return new(rates, new Currencies(), settings, new WhatsAppSettingsResolver(new SettingsReader(platform), settings, null!, null!),
            new FakeTimeProvider(new DateTimeOffset(2026, 10, 15, 12, 0, 0, TimeSpan.Zero)));
    }

    private sealed class SettingsReader(WhatsAppPlatformSettingsRow? platform) : IWhatsAppSettingsReader
    {
        public Task<WhatsAppPlatformSettingsRow?> FindPlatformAsync(CancellationToken ct) => Task.FromResult(platform);
        public Task<WhatsAppOrganizationSettingsRow?> FindOrganizationAsync(CancellationToken ct) =>
            Task.FromResult<WhatsAppOrganizationSettingsRow?>(null);
    }

    private sealed class Rates(params (string Country, Money Price)[] prices) : IWhatsAppRateReader
    {
        public Task<Money?> FindAsync(string countryCode, WhatsAppPricingCategory category, DateOnly date, CancellationToken ct) =>
            Task.FromResult(prices.Where(price => price.Country == countryCode).Select(price => (Money?)price.Price).FirstOrDefault());

        public Task<(string CountryCode, Money Price)?> FindFallbackAsync(WhatsAppPricingCategory category, DateOnly date, CancellationToken ct) =>
            Task.FromResult(prices.OrderBy(price => price.Country, StringComparer.Ordinal)
                .Select(price => ((string CountryCode, Money Price)?)(price.Country, price.Price)).FirstOrDefault());
    }

    private sealed class Currencies : ICurrencyCatalog
    {
        public Task<IReadOnlyList<CurrencyCatalogEntry>> ListAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<CurrencyCatalogEntry>>([]);
        public Task<CurrencyCatalogEntry?> FindAsync(string code, CancellationToken cancellationToken) =>
            Task.FromResult<CurrencyCatalogEntry?>(new CurrencyCatalogEntry(code, "840", 2, "US$", true, 1, []));
    }

    private sealed class Settings : IWhatsAppChannelSettings
    {
        public bool IsEnabled => true;
        public string? PhoneNumberId => null;
        public string? ContactPhone => null;
        public IReadOnlyList<string> ConfiguredCountries => ["AR"];
        public int DailyAuthCodeLimit => 100;
        public string? CountryOf(string e164) => e164.StartsWith("+54", StringComparison.Ordinal) ? "AR" : e164.StartsWith("+598", StringComparison.Ordinal) ? "UY" : null;
        public Result ValidateNewDestination(LoginCodeDestination destination, IReadOnlyList<string> allowedCountries) => Result.Success();
    }
}

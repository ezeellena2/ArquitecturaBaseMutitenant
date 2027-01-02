using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Features;
using ArquitecturaBaseMultitenant.Application.Services.Features;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Configurations.Platform;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Readers;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Services.Features;

/// <summary>Modelo separado, sin proveedor activo. El contrato, la excepción y la auditoría conservan sus identidades.</summary>
public sealed class ModulePersistenceTests
{
    private const string Key = "fixture.days";
    private static readonly Guid Owner = Guid.CreateVersion7();
    private static readonly Guid Other = Guid.CreateVersion7();
    private static readonly DateTime Start = new(2027, 3, 1, 3, 0, 0, DateTimeKind.Utc);
    private static readonly Money Charge = new(90.50m, CurrencyCode.Create("ARS").Value);
    private static readonly Money Budget = new(4.1234m, CurrencyCode.Create("USD").Value);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void Isolated_model_has_unique_keys_precision_and_a_bounded_lookup_index()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql();
        options.UseOpenIddict<Guid>();
        using var context = new ApplicationDbContext(options.Options, new NoTenant(),
            [.. PersistenceModelContributors.Discover(), new CommercialMapping()]);
        var prices = context.Model.FindEntityType(typeof(ModulePrice))!;
        Assert.True(prices.FindProperty("Version")!.IsConcurrencyToken);
        var sql = new ModulePriceReader(context).Query("fixture", Start).ToQueryString();
        Assert.Equal(2, sql.Split("LIMIT 1", StringSplitOptions.None).Length - 1);
        Assert.Contains("ORDER BY", sql, StringComparison.Ordinal);
        Assert.Contains("DESC", sql, StringComparison.Ordinal);
        Assert.DoesNotContain("Reason", sql, StringComparison.Ordinal);
        Assert.Contains("xmin", sql, StringComparison.Ordinal);
        Assert.Contains("<=", sql, StringComparison.Ordinal);
        Assert.Contains(" > ", sql, StringComparison.Ordinal);
        Assert.Equal("platform", prices.GetSchema());
        Assert.Equal("ModulePrices", prices.GetTableName());
        Assert.Equal(18, prices.FindProperty("Amount")!.GetPrecision());
        Assert.Equal(2, prices.FindProperty("Amount")!.GetScale());
        Assert.Equal("jsonb", prices.FindProperty("Limits")!.GetColumnType());
        Assert.Contains(prices.GetIndexes(), i => i.IsUnique && i.Properties.Select(p => p.Name).SequenceEqual(["FeatureKey", "StartsOn"]));
        Assert.Contains(prices.GetIndexes(), i => i.Properties.Select(p => p.Name).SequenceEqual(["FeatureKey", "StartsAtUtc"]));
        var special = context.Model.FindEntityType(typeof(TenantLimitOverride))!;
        Assert.True(special.FindProperty("Version")!.IsConcurrencyToken);
        Assert.Equal("platform", special.GetSchema());
        Assert.Equal(4, special.FindProperty("Value")!.GetScale());
        Assert.Contains(special.GetIndexes(), i => i.IsUnique && i.Properties.Select(p => p.Name).SequenceEqual(["TenantId", "LimitKey"]));
    }

    [Fact]
    public async Task Monetary_unit_is_optional_referenced_and_writes_require_a_transaction()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql();
        options.UseOpenIddict<Guid>();
        using var context = new ApplicationDbContext(options.Options, new NoTenant(),
            [.. PersistenceModelContributors.Discover(), new CommercialMapping()]);
        var special = context.Model.FindEntityType(typeof(TenantLimitOverride))!;
        var currency = special.FindProperty("Currency")!;
        Assert.True(currency.IsNullable);
        Assert.Contains(special.GetForeignKeys(), fk => fk.Properties.Contains(currency)
            && fk.PrincipalEntityType.ClrType == typeof(Domain.ReferenceData.Currency));
        var prices = new ModulePriceRepository(context);
        var exceptions = new TenantLimitOverrideRepository(context);
        await Assert.ThrowsAsync<InvalidOperationException>(() => prices.LockTermsAsync(Ct));
        await Assert.ThrowsAsync<InvalidOperationException>(() => exceptions.FindForUpdateAsync(Owner, Key, Ct));
    }

    [Fact]
    public void Published_price_round_trips_the_original_amount_limits_and_notice()
    {
        var price = Price(12);
        var published = new ModulePublishedPriceRow(price, "America/Argentina/Buenos_Aires", 30, Start.AddDays(-30), 15);
        var entity = ModulePriceMapping.ToEntity(published, "Publicación");
        var read = ModulePriceMapping.ToRow(ModulePriceMapping.Project(new[] { entity }.AsQueryable()).Single());
        Assert.Equal(price.Id, read.Price.Id);
        Assert.Equal(Charge, read.Price.Amount);
        Assert.Equal(12, read.Price.Limits[0].Count);
        Assert.Equal(Budget, read.Price.Limits[1].Amount);
        Assert.Equal(published, read with { Price = price });
        Assert.Equal("Publicación", entity.Reason);
        Assert.Equal("Month", entity.Interval);
        using var json = JsonDocument.Parse(entity.Limits);
        Assert.Equal(12, json.RootElement[0].GetProperty("value").GetInt32());
        Assert.Equal("USD", json.RootElement[1].GetProperty("value").GetProperty("currency").GetString());
        Assert.IsAssignableFrom<IGrowsWithoutBound>(entity);
        Assert.Equal(SecurityEventType.ModulePricePublished, ((IGlobalSecurityAudited)entity).SecurityEventType);
    }

    [Fact]
    public async Task Only_the_accepted_revision_and_requested_organization_are_read_in_one_batch()
    {
        var accepted = Price(7);
        var source = new Source(accepted);
        var reader = new OrganizationModuleLimitResolver(source, source);
        var rows = await reader.ListAsync(Owner, [Key, "fixture.budget"], Ct);
        Assert.Equal(7, rows.Single(r => r.Key == Key).Plan?.Limit.Count);
        Assert.Equal(Budget, rows.Single(r => r.Key != Key).Plan?.Limit.Amount);
        Assert.Equal(9, rows.Single(r => r.Key == Key).Special?.Limit.Count);
        Assert.Equal(1, source.Lookups);
        Assert.All(rows, r => Assert.Equal(Owner, r.OrganizationId));
        Assert.Empty(await reader.ListAsync(Other, [], Ct));
        Assert.Equal(1, source.Lookups);
        source.TenantId = Other;
        await Assert.ThrowsAsync<InvalidOperationException>(() => reader.ListAsync(Owner, [Key], Ct));
        Assert.Equal(1, source.Lookups);
    }

    private static ModulePriceRow Price(int count) => new(Guid.CreateVersion7(), "fixture", Charge,
        new(2027, 3, 1), Start, [new(Key, count, null), new("fixture.budget", null, Budget)]);

    private sealed class NoTenant : ITenantContext
    {
        public Guid? TenantId => null;
        public TenantKind? TenantKind => null;
        public Guid RequiredTenantId => throw new NotSupportedException();
    }

    private sealed class CommercialMapping : IPersistenceModelContributor
    {
        public string ConfigurationNamespace => typeof(ModulePriceConfiguration).Namespace!;
        public IReadOnlyDictionary<Type, string> GlobalEntities { get; } = new Dictionary<Type, string>
        {
            [typeof(ModulePrice)] = "platform",
            [typeof(TenantLimitOverride)] = "platform",
        };

        public void Configure(ModelBuilder builder)
        {
            ModulePriceConfiguration.Configure(builder.Entity<ModulePrice>());
            TenantLimitOverrideConfiguration.Configure(builder.Entity<TenantLimitOverride>());
        }
    }

    private sealed class Source(ModulePriceRow accepted) : IModuleCoverageReader, IModuleLimitDataReader
    {
        internal Guid TenantId { get; set; } = Owner;
        internal int Lookups { get; private set; }

        public Task<IReadOnlyList<ModuleCoverageRow>> ListAsync(Guid organizationId, IReadOnlyCollection<string> modules, CancellationToken ct)
        {
            Assert.Equal(Owner, organizationId);
            Assert.Equal("fixture", Assert.Single(modules));
            return Task.FromResult<IReadOnlyList<ModuleCoverageRow>>([new(TenantId, "fixture", accepted.Id, Start.AddMonths(1), null)]);
        }

        public Task<IReadOnlyList<ModulePriceRow>> ListPricesAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct)
        {
            Assert.Equal(accepted.Id, Assert.Single(ids));
            Lookups++;
            return Task.FromResult<IReadOnlyList<ModulePriceRow>>([accepted]);
        }

        public Task<IReadOnlyList<ModuleOverrideRow>> ListOverridesAsync(Guid organizationId, IReadOnlyCollection<string> keys, CancellationToken ct)
        {
            Assert.Equal(Owner, organizationId);
            Assert.Contains(Key, keys);
            return Task.FromResult<IReadOnlyList<ModuleOverrideRow>>([new(Owner, new(Key, 9, null), Start.AddDays(7))]);
        }
    }
}

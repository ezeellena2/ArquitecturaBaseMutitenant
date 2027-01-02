using System.Collections.Immutable;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.Extensions.Logging.Abstractions;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.ReferenceData;
using ArquitecturaBaseMultitenant.Application.Models.Features;
using ArquitecturaBaseMultitenant.Application.Services.Features;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Infrastructure.ReferenceData;
using ArquitecturaBaseMultitenant.Infrastructure.Time;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Services.Features;

/// <summary>Los plazos se vuelven a leer al guardar. Solo las publicaciones nuevas usan los nuevos plazos.</summary>
public sealed class ModulePriceStorageTests
{
    private const string Days = "fixture.days";
    private const string Budget = "fixture.budget";
    private static readonly FeatureDefinition Module = new("fixture", FeatureScope.Business, false);
    private static readonly DateOnly Start = new(2027, 2, 1);
    private static readonly CurrencyCode Pesos = CurrencyCode.Create("ARS").Value;
    private static readonly Money Amount = new(90.25m, Pesos);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private readonly FakeTimeProvider clock = new(new DateTimeOffset(2027, 1, 1, 3, 0, 0, TimeSpan.Zero));
    private readonly Store store = new();
    private readonly JsonReferenceDataCatalog data = new();

    private ModuleCalendarPolicy Calendar => new(new TimeZoneService(clock), data, clock);
    private ModulePriceWriter Writer => new(store, Calendar, new ModuleLimitResolver([new Contributor()]), data);
    private ModulePriceResolver Reader => new(store, Calendar, clock);

    [Fact]
    public async Task Publication_is_append_only_and_reads_current_and_next_without_editing_the_first_revision()
    {
        var first = await Writer.PublishAsync(Module, Amount, Start, [new(Days, 20, null)], " Primera ", Ct);
        Assert.True(first.IsSuccess);
        var second = await Writer.PublishAsync(Module, new Money(100, Pesos), Start.AddMonths(1), [], "Segunda", Ct);
        Assert.True(second.IsSuccess);
        var repeated = await Writer.PublishAsync(Module, new Money(110, Pesos), Start, [], "Corrección", Ct);
        Assert.Equal(ModulePriceErrors.Duplicate, repeated.Error);
        Assert.Equal(2, store.Prices.Count);
        var before = await Reader.ReadAsync(Module.Key, Ct);
        Assert.Null(before.Value.Current);
        Assert.Equal(first.Value, before.Value.Next?.Price.Id);
        Assert.Equal(Amount, before.Value.Next?.Price.Amount);
        Assert.Equal("Primera", store.Prices[0].Reason);
        Assert.Equal(20, Assert.Single(before.Value.Next!.Price.Limits).Count);
        clock.SetUtcNow(new DateTimeOffset(2027, 2, 1, 3, 0, 0, TimeSpan.Zero));
        var after = await Reader.ReadAsync(Module.Key, Ct);
        Assert.Equal(first.Value, after.Value.Current?.Price.Id);
        Assert.Equal(second.Value, after.Value.Next?.Price.Id);
        Assert.Equal(2, store.Reads);
    }

    [Fact]
    public async Task Terms_are_versioned_and_the_published_notice_is_never_recalculated()
    {
        var original = store.Terms;
        var published = await Writer.PublishAsync(Module, Amount, Start, [], "Inicial", Ct);
        Assert.True(published.IsSuccess);
        var confirmed = Assert.Single(store.Prices).Publication;
        Assert.Equal(original.Version, confirmed.TermsRevision);
        Assert.Equal(30, confirmed.NoticeDays);
        Assert.Equal(confirmed.Price.StartsAtUtc.AddDays(-30), confirmed.NoticeDueAtUtc);
        Assert.Equal("America/Argentina/Buenos_Aires", confirmed.TimeZoneId);

        // P17 es la única escritura de plazos. PlatformSettingsServiceTests cubre sus rechazos y la versión.
        store.Terms = new(1, 90, original.Version + 1);
        var current = (await Reader.ReadAsync(Module.Key, Ct)).Value;
        Assert.Equal(1, current.Terms.TrialDays);
        Assert.Equal(90, current.Window.NoticeDays);
        Assert.Equal(confirmed, current.Next);
        Assert.True((await Writer.PublishAsync(Module, Amount, Start.AddDays(1), [], "Sin aviso", Ct)).IsFailure);
        Assert.Single(store.Prices);
        Assert.Equal(original.Version + 1, current.Terms.Version);
    }

    [Fact]
    public async Task Invalid_prices_and_limits_never_reach_storage()
    {
        var dollars = new Money(90, CurrencyCode.Create("USD").Value);
        await RejectAsync(dollars, []);
        await RejectAsync(new Money(0, Pesos), []);
        await RejectAsync(new Money(1.125m, Pesos), []);
        await RejectAsync(Amount, [new("other.days", 3, null)]);
        await RejectAsync(Amount, [new("fixture.unknown", 3, null)]);
        await RejectAsync(Amount, [new(Days, 3, null), new(Days, 4, null)]);
        await RejectAsync(Amount, [new(Days, 0, null)]);
        await RejectAsync(Amount, [new(Days, 51, null)]);
        await RejectAsync(Amount, [new(Days, null, Amount)]);
        await RejectAsync(Amount, [new(Budget, null, dollars)]);
        await RejectAsync(Amount, [new(Budget, null, new Money(201, Pesos))]);
        Assert.True((await Writer.PublishAsync(Module, Amount, Start, [], " ", Ct)).IsFailure);
        Assert.Empty(store.Prices);
        Assert.True((await Writer.PublishAsync(Module, Amount, Start, [new(Budget, null, Amount)], "Válido", Ct)).IsSuccess);

        async Task RejectAsync(Money money, ImmutableArray<ModuleLimitCeiling> limits) =>
            Assert.Equal(ModulePriceErrors.Invalid, (await Writer.PublishAsync(Module, money, Start, limits, "Prueba", Ct)).Error);
    }

    [Fact]
    public async Task Publication_respects_catalog_precision_and_the_storage_scale_without_rounding_the_quote()
    {
        var resolver = new ModuleLimitResolver([new Contributor()]);
        var writer = new ModulePriceWriter(store, Calendar, resolver, new Currencies(0));
        Assert.Equal(ModulePriceErrors.Invalid, (await writer.PublishAsync(Module, Amount, Start, [], "Fracción", Ct)).Error);
        var whole = new Money(90, Pesos);
        Assert.True((await writer.PublishAsync(Module, whole, Start, [], "Entero", Ct)).IsSuccess);
        writer = new ModulePriceWriter(store, Calendar, resolver, new Currencies(3));
        Assert.Equal(ModulePriceErrors.Invalid,
            (await writer.PublishAsync(Module, new Money(1.234m, Pesos), Start.AddDays(1), [], "Exceso", Ct)).Error);
        Assert.Equal(whole, Assert.Single(store.Prices).Publication.Price.Amount);
    }

    private sealed class Currencies(int minorUnits) : ICurrencyCatalog
    {
        public Task<IReadOnlyList<CurrencyCatalogEntry>> ListAsync(CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<CurrencyCatalogEntry?> FindAsync(string code, CancellationToken cancellationToken) =>
            Task.FromResult<CurrencyCatalogEntry?>(new(code, "032", minorUnits, "$", true, null, []));
    }

    private sealed class Contributor : IModuleLimitContributor
    {
        public IReadOnlyList<ModuleLimitDefinition> Limits =>
            [new(Days, ModuleLimitKind.Count, 10, 1), new(Budget, ModuleLimitKind.Amount, null, null)];

        public Task<ModuleLimitValue> ReadPlatformMaximumAsync(string key, CancellationToken cancellationToken) =>
            Task.FromResult(key == Days ? new ModuleLimitValue(50, null) : new ModuleLimitValue(null, new Money(200, Pesos)));
    }

    [Fact]
    public async Task Publication_requires_permission_and_commits_the_corresponding_event_once()
    {
        var actor = new Operator();
        var work = new FakeUnitOfWork();
        var service = new ModulePriceService(actor, Writer, actor, actor, actor, actor, work, null!, null!, clock, NullLogger<ModulePriceService>.Instance);
        Assert.True((await service.PublishAsync(Module.Key, Amount, Start, [], "Sin acceso", Ct)).IsFailure);
        actor.Allowed = true;
        Assert.True((await service.PublishAsync(Module.Key, Amount, Start, [], " ", Ct)).IsFailure);
        Assert.Equal(0, work.Transactions);
        Assert.Empty(store.Prices);
        var saved = await service.PublishAsync(Module.Key, Amount, Start, [], " Precio publicado ", Ct);
        Assert.True(saved.IsSuccess);
        Assert.Equal(1, work.Commits);
        var entry = Assert.Single(actor.Events);
        Assert.Equal(SecurityEventType.ModulePricePublished, entry.Type);
        Assert.Equal(actor.UserId, entry.ActorId);
        Assert.Null(entry.TargetTenantId);
        Assert.Equal("Precio publicado", entry.Reason);
        Assert.Contains(saved.Value.ToString(), entry.Changes, StringComparison.Ordinal);
        Assert.Equal(ModulePriceErrors.Duplicate,
            (await service.PublishAsync(Module.Key, Amount, Start, [], "Repetida", Ct)).Error);
        Assert.Single(actor.Events);
        Assert.Single(store.Prices);
        Assert.Equal(1, work.Rollbacks);
    }

    private sealed class Operator : ICurrentUser, IRequestInfo, IPlatformPermissionService, ISecurityEventRepository, IFeatureCatalog
    {
        internal bool Allowed { get; set; }
        internal List<SecurityEvent> Events { get; } = [];
        public Guid? UserId { get; } = Guid.CreateVersion7();
        public Access? Access => Domain.Users.Access.Platform;
        public string? IpAddress => "203.0.113.27";
        public string? UserAgent => null;
        public IReadOnlyList<FeatureDefinition> All => [Module];
        public void Add(SecurityEvent item) => Events.Add(item);
        public Task<IReadOnlyList<string>> GetPermissionsAsync(Guid userId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task<bool> HasPermissionAsync(Guid userId, string permission, CancellationToken cancellationToken) =>
            Task.FromResult(Allowed && userId == UserId && permission == PlatformPermissions.Modules.Manage);
    }

    private sealed class Store : IModulePriceRepository, IModulePriceReader
    {
        internal ModuleTermsRow Terms { get; set; } = new(14, 30, 7);
        internal int Reads { get; private set; }
        internal List<(ModulePublishedPriceRow Publication, string Reason)> Prices { get; } = [];

        public Task<ModuleTermsRow> LockTermsAsync(CancellationToken ct) => Task.FromResult(Terms);

        public Task<bool> ExistsAsync(string key, DateOnly startsOn, CancellationToken ct) =>
            Task.FromResult(Prices.Any(x => x.Publication.Price.FeatureKey == key && x.Publication.Price.StartsOn == startsOn));

        public void Add(ModulePublishedPriceRow publication, string reason) => Prices.Add((publication, reason));

        public Task<(ModuleTermsRow Terms, IReadOnlyDictionary<string, (ModulePublishedPriceRow? Current, ModulePublishedPriceRow? Next)> Prices)>
            ListAsync(IReadOnlyCollection<string> keys, DateTime nowUtc, CancellationToken ct) => throw new NotSupportedException();
        public Task<Application.Common.Pagination.PagedResult<ModulePriceHistoryRow>> ListHistoryAsync(string key,
            Application.Common.Pagination.PagedRequest page, CancellationToken ct) => throw new NotSupportedException();
        public Task<ModulePriceSnapshotRow> ReadAsync(string key, DateTime nowUtc, CancellationToken ct)
        {
            Reads++;
            var prices = Prices.Select(x => x.Publication).Where(x => x.Price.FeatureKey == key).ToArray();
            var current = prices.Where(x => x.Price.StartsAtUtc <= nowUtc).MaxBy(x => x.Price.StartsAtUtc);
            var next = prices.Where(x => x.Price.StartsAtUtc > nowUtc).MinBy(x => x.Price.StartsAtUtc);
            return Task.FromResult(new ModulePriceSnapshotRow(Terms, current, next));
        }
    }
}

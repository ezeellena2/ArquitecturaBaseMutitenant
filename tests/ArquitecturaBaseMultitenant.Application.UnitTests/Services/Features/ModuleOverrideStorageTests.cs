using System.Globalization;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Readers;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Features;
using ArquitecturaBaseMultitenant.Application.Models.Tenancy;
using ArquitecturaBaseMultitenant.Application.Services.Features;
using ArquitecturaBaseMultitenant.Application.Services.Platform;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Settings;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Time;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Services.Features;

/// <summary>La autorización, la revisión y la auditoría pertenecen a la misma organización y clave.</summary>
public sealed class ModuleOverrideStorageTests : IDisposable
{
    public void Dispose() => store.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private const string Budget = "fixture.budget";
    private const string Key = "fixture.messages";
    private static readonly DateOnly Today = new(2027, 1, 1);
    private static readonly Guid Owner = Guid.CreateVersion7();
    private static readonly Guid Operator = Guid.CreateVersion7();
    private readonly Store store = new();
    private readonly FakeUnitOfWork work = new();
    private readonly FakeTimeProvider clock = new(new DateTimeOffset(2027, 1, 2, 2, 59, 59, TimeSpan.Zero));

    private ModuleOverrideService Service => new(new PlatformActionGuard(store, store, store),
        new ModuleOverrideWriter(store, new ModuleLimitResolver([store]), store, store, new TimeZoneService(clock), store, store, clock),
        null!, null!, work, clock, NullLogger<ModuleOverrideService>.Instance);

    [Fact]
    public async Task Unknown_target_missing_reason_and_denied_permission_never_reach_storage()
    {
        Assert.True((await Service.SetAsync(Guid.CreateVersion7(), Key, new(5, null), null, 0, "Ajeno", Ct)).IsFailure);
        Assert.True((await Service.SetAsync(Owner, Key, new(5, null), null, 0, " ", Ct)).IsFailure);
        store.Allowed = false;
        Assert.True((await Service.SetAsync(Owner, Key, new(5, null), null, 0, "Denegado", Ct)).IsFailure);
        Assert.True((await Service.RemoveAsync(Owner, Key, 0, "Denegado", Ct)).IsFailure);
        Assert.Equal(0, work.Transactions);
        Assert.Null(store.Row);
        Assert.Empty(store.Events);
    }

    [Fact]
    public async Task Local_end_is_exclusive_and_only_a_valid_version_changes_the_audited_override()
    {
        Assert.True((await Service.SetAsync(Owner, Key, new(5, null), Today, 0, " Alta ", Ct)).IsSuccess);
        var row = Assert.IsType<TenantLimitOverride>(store.Row);
        Assert.Equal(new DateTime(2027, 1, 2, 3, 0, 0, DateTimeKind.Utc), row.ExpiresAtUtc);
        Assert.Null(row.Currency);
        Assert.Equal(Owner, ((IGlobalSecurityAudited)row).SecurityEventTargetTenantId);
        Assert.Equal(1, work.Commits);
        var entry = Assert.Single(store.Events);
        Assert.Equal(SecurityEventType.TenantLimitOverrideChanged, entry.Type);
        Assert.Equal(Owner, entry.TargetTenantId);
        Assert.Equal(Operator, entry.ActorId);
        Assert.Equal("Alta", entry.Reason);
        Assert.Contains(Key, entry.Changes, StringComparison.Ordinal);

        clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(ModuleRequestErrors.ExpiryInPast, (await Service.SetAsync(Owner, Key, new(3, null), Today, row.Version, "Fin", Ct)).Error);
        Assert.Equal(RequestErrors.ConcurrencyConflict, (await Service.RemoveAsync(Owner, Key, row.Version + 1, "Vieja", Ct)).Error);
        Assert.True((await Service.SetAsync(Owner, Key, new(21, null), null, row.Version, "Exceso", Ct)).IsFailure);
        Assert.Equal(5, row.Value);
        Assert.Single(store.Events);
        Assert.True((await Service.SetAsync(Owner, Key, new(10, null), null, row.Version, "Sin fecha", Ct)).IsSuccess);
        Assert.Null(row.ExpiresAtUtc);
        Assert.True((await Service.RemoveAsync(Owner, Key, row.Version, "Retiro", Ct)).IsSuccess);
        Assert.Null(store.Row);
        Assert.Equal(3, store.Events.Count);
        Assert.Equal(3, work.Commits);
        Assert.Equal(3, work.Rollbacks);
    }

    [Fact]
    public async Task Monetary_override_keeps_its_currency_and_never_turns_into_a_count_or_a_different_currency()
    {
        var usd = CurrencyCode.Create("USD").Value;
        var pesos = CurrencyCode.Create("ARS").Value;
        var amount = new Money(8.1234m, usd);
        var accepted = new ModuleLimitValue(null, amount);
        var definition = store.Limits.Single(limit => limit.Key == Budget);
        Assert.True((await Service.SetAsync(Owner, Budget, accepted, null, 0, "Presupuesto", Ct)).IsSuccess);
        var row = Assert.IsType<TenantLimitOverride>(store.Row);
        Assert.Equal("USD", row.Currency);
        Assert.Equal(amount.Amount, row.Value);
        var saved = ModuleLimitDataReader.ToLimit(Budget, row.Value, row.Currency);
        Assert.Equal(amount, saved.Amount);
        Assert.Null(saved.Count);
        Assert.Equal(8, ModuleLimitDataReader.ToLimit(Key, 8, null).Count);
        Assert.Throws<InvalidOperationException>(() => ModuleLimitDataReader.ToLimit(Key, 8.5m, null));
        Assert.True((await Service.SetAsync(Owner, Budget, new(2, null), null, row.Version, "Cantidad", Ct)).IsFailure);
        Assert.True((await Service.SetAsync(Owner, Budget, new(null, new Money(1.00001m, usd)), null, row.Version, "Precisión", Ct)).IsFailure);
        Assert.True((await Service.SetAsync(Owner, Budget, new(null, new Money(21, usd)), null, row.Version, "Exceso", Ct)).IsFailure);
        store.Currency = pesos;
        Assert.True((await Service.SetAsync(Owner, Budget, accepted, null, row.Version, "Otra moneda", Ct)).IsFailure);
        Assert.Throws<InvalidOperationException>(() => ModuleLimitPolicy.Resolve(definition, new(Budget, null, new Money(20, pesos)),
            null, (saved, null), clock.GetUtcNow().UtcDateTime));
        Assert.Equal("USD", row.Currency);
        Assert.Equal(amount.Amount, row.Value);
        Assert.Equal(1, work.Commits);
        Assert.Single(store.Events);
    }

    [Fact]
    public async Task Budget_audit_keeps_each_original_amount_and_currency_including_zero_and_removal()
    {
        var usd = CurrencyCode.Create("USD").Value;
        var pesos = CurrencyCode.Create("ARS").Value;
        var original = new Money(8.1234m, usd);
        var changed = new Money(9.4321m, usd);
        var explicitPesos = new Money(9.4321m, pesos);
        var zero = new Money(0m, pesos);
        await SaveAsync(original);
        AssertChange(null, original);
        await SaveAsync(changed);
        AssertChange(original, changed);
        await SaveAsync(changed);
        using (var same = JsonDocument.Parse(store.Events[^1].Changes))
            Assert.False(same.RootElement.TryGetProperty("limits." + Budget, out _));

        store.Currency = pesos;
        Assert.True((await Service.SetAsync(Owner, Budget, new(null, changed), null, store.Row!.Version, "Rechazado", Ct)).IsFailure);
        Assert.Equal(3, store.Events.Count);
        await SaveAsync(explicitPesos);
        AssertChange(changed, explicitPesos);
        await SaveAsync(zero);
        AssertChange(explicitPesos, zero);
        Assert.True((await Service.RemoveAsync(Owner, Budget, store.Row!.Version, "Retiro", Ct)).IsSuccess);
        AssertChange(zero, null);
        Assert.Equal(6, store.Events.Count);
        Assert.Equal(6, work.Commits);

        async Task SaveAsync(Money amount) =>
            Assert.True((await Service.SetAsync(Owner, Budget, new(null, amount), null, store.Row?.Version ?? 0, "Excepción", Ct)).IsSuccess);

        void AssertChange(Money? before, Money? after)
        {
            var entry = store.Events[^1];
            Assert.Equal(Owner, entry.TargetTenantId);
            using var data = JsonDocument.Parse(entry.Changes);
            Assert.False(data.RootElement.TryGetProperty("limits." + Budget + ".budgetChanged", out _));
            var change = data.RootElement.GetProperty("limits." + Budget);
            Check(change.GetProperty("before"), before);
            Check(change.GetProperty("after"), after);
        }

        static void Check(JsonElement value, Money? expected)
        {
            if (expected is null)
            {
                Assert.Equal(JsonValueKind.Null, value.ValueKind);
                return;
            }
            Assert.Equal(expected.Amount, value.GetProperty("amount").GetDecimal());
            Assert.Equal(expected.Currency.Value, value.GetProperty("currency").GetString());
        }
    }

    [Fact]
    public void Commercial_events_and_settings_fields_have_translations()
    {
        var resources = AuditTexts.ResourceManager;
        foreach (var key in new[] { "SecurityEvent.ModulePricePublished", "SecurityEvent.TenantLimitOverrideChanged",
            "Field.modulePriceNoticeDays", "Field.moduleTrialDays" })
        {
            var spanish = resources.GetString(key, CultureInfo.GetCultureInfo("es"));
            var english = resources.GetString(key, CultureInfo.GetCultureInfo("en"));
            Assert.False(string.IsNullOrWhiteSpace(spanish));
            Assert.False(string.IsNullOrWhiteSpace(english));
            Assert.NotEqual(spanish, english);
        }
    }

    private sealed class Store : ITenantLimitOverrideRepository, IModuleLimitContributor, ITenantReader,
        ITenantSettingsRepository, ISecurityEventRepository, IRequestInfo, IPlatformScopeAccessService, ITenantScope, IDisposable
    {
        internal CurrencyCode Currency { get; set; } = CurrencyCode.Create("USD").Value;
        internal bool Allowed { get; set; } = true;
        internal TenantLimitOverride? Row { get; private set; }
        internal List<SecurityEvent> Events { get; } = [];
        private bool entered;
        public string? IpAddress => null;
        public string? UserAgent => null;
        public IReadOnlyList<ModuleLimitDefinition> Limits => [new(Key, ModuleLimitKind.Count, 10, 1), new(Budget, ModuleLimitKind.Amount, null, null)];
        public Task<ModuleLimitValue> ReadPlatformMaximumAsync(string key, CancellationToken ct) =>
            Task.FromResult(key == Key ? new ModuleLimitValue(20, null) : new ModuleLimitValue(null, new Money(20, Currency)));

        public Task<Result<Guid>> AuthorizeAsync(Guid tenantId, string reason, CancellationToken ct,
            string permission = PlatformPermissions.Tenants.Manage, SecurityEventChanges? evidence = null)
        {
            Assert.False(entered);
            Assert.Equal(PlatformPermissions.Tenants.Manage, permission);
            return Task.FromResult<Result<Guid>>(Allowed ? Operator : TenantErrors.NotFound);
        }

        public IDisposable Enter(Guid tenantId)
        {
            Assert.Equal(Owner, tenantId);
            entered = true;
            return this;
        }

        public IDisposable Enter(Guid tenantId, TenantKind kind) => throw new NotSupportedException();
        public void Dispose() => entered = false;
        public Task<TenantRow?> FindByIdAsync(Guid tenantId, CancellationToken ct) =>
            Task.FromResult<TenantRow?>(tenantId == Owner ? new(Owner, TenantKind.Business, TenantStatus.Active, "Ejemplo") : null);
        public Task<IReadOnlyList<TenantRow>> ListActiveBusinessesAsync(CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<TenantRow>> ListBusinessesAsync(CancellationToken ct) => throw new NotSupportedException();
        public Task<TenantSettings?> GetCurrentAsync(CancellationToken ct) =>
            Task.FromResult<TenantSettings?>(TenantSettings.Create("es-AR", "America/Argentina/Buenos_Aires", "ARS"));
        public Task<TenantSettings?> GetCurrentAsync(uint version, CancellationToken ct) => throw new NotSupportedException();
        public void Add(TenantSettings settings) => throw new NotSupportedException();
        public void MarkUpdated(TenantSettings settings) => throw new NotSupportedException();
        public void Add(SecurityEvent item) => Events.Add(item);
        public void Add(TenantLimitOverride row) => Row = row;
        public void MarkUpdated(TenantLimitOverride row, uint version) => Assert.Same(Row, row);
        public void Remove(TenantLimitOverride row, uint version) => Row = null;

        public Task<TenantLimitOverride?> FindForUpdateAsync(Guid tenantId, string key, CancellationToken ct)
        {
            Assert.True(entered);
            Assert.Equal(Owner, tenantId);
            Assert.True(key is Key or Budget);
            return Task.FromResult(Row);
        }
    }
}

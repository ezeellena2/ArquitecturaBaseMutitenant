using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.ReferenceData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Validation;
using ArquitecturaBaseMultitenant.Application.Services.Platform;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Helpdesk;

/// <summary>Comprueba ambos presupuestos de Plataforma en la misma edición de Soporte.</summary>
public sealed partial class HelpdeskSettingsServiceTests
{
    [Fact]
    public void Organization_limits_expose_only_submission_and_upload_settings()
    {
        var response = new HelpdeskLimitsResponse(10, 5, 4, HelpdeskCapture.Types, true);
        var json = JsonSerializer.SerializeToElement(response, JsonSerializerOptions.Web);
        string[] expected = ["captureTypes", "maxCaptureMegabytes", "maxCaptures", "requestsPerHour", "storageAvailable", "video"];
        Assert.Equal(expected, json.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        Assert.Equal(JsonValueKind.Null, json.GetProperty("video").ValueKind);
        var enabled = response with { Video = new(1024 * 1024, 60, 1024, [FileMediaTypes.VideoMp4]) };
        var withVideo = JsonSerializer.SerializeToElement(enabled, JsonSerializerOptions.Web);
        Assert.Equal(expected, withVideo.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        string[] upload = ["blockBytes", "maxBytes", "maxDurationSeconds", "mediaTypes"];
        Assert.Equal(upload, withVideo.GetProperty("video").EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
    }

    private static CurrencyCode Currency => CurrencyCode.Create("USD").Value;
    private static Money Amount(decimal value) => new(value, Currency);
    private static UpdateHelpdeskSettingsRequest Both => Change with
    {
        DailyIncidentLimit = 3,
        DailyClassificationBudget = Amount(1.005m),
        MonthlyClassificationBudget = Amount(10.25m),
    };

    [Fact]
    public async Task Classification_limits_use_the_platform_currency_one_lock_and_one_operator_event()
    {
        using var fixture = new ServiceFixture<HelpdeskSettingsService>(new UpdateHelpdeskSettingsRequestValidator());
        var store = new Store();
        var uow = new FakeUnitOfWork();
        var service = BudgetService(fixture, store, uow);
        var initial = (await service.GetAsync(Ct)).Value;
        Assert.Equal("USD", initial.ClassificationCurrency);
        Assert.Null(initial.DailyClassificationBudget);
        Assert.Null(initial.MonthlyClassificationBudget);

        var result = (await service.UpdateAsync(Both, Ct)).Value;
        Assert.Equal(Amount(1.01m), result.DailyClassificationBudget);
        Assert.Equal(Amount(10.25m), result.MonthlyClassificationBudget);
        Assert.Equal("USD", result.ClassificationCurrency);
        Assert.Equal(3, result.DailyIncidentLimit);
        Assert.Equal(1, uow.Transactions);
        Assert.Equal(1, uow.Commits);
        Assert.Equal(1, store.BudgetWrites);
        Assert.Same(store.Saved, store.BudgetTarget);
        var item = Assert.Single(store.Events);
        Assert.Equal(store.UserId, item.ActorId);
        Assert.Equal("Ajustar   cupos", item.Reason);
        using var changes = JsonDocument.Parse(item.Changes);
        var root = changes.RootElement;
        Assert.Equal(3, root.GetProperty("helpdeskDailyIncidentLimit").GetProperty("after").GetInt32());
        var daily = root.GetProperty("helpdeskDailyClassificationBudget");
        Assert.Equal(JsonValueKind.Null, daily.GetProperty("before").ValueKind);
        Assert.Equal(1.01m, daily.GetProperty("after").GetProperty("amount").GetDecimal());
        Assert.Equal("USD", daily.GetProperty("after").GetProperty("currency").GetString());
        var monthly = root.GetProperty("helpdeskMonthlyClassificationBudget").GetProperty("after");
        Assert.Equal(10.25m, monthly.GetProperty("amount").GetDecimal());
        Assert.Equal("USD", monthly.GetProperty("currency").GetString());
    }

    [Fact]
    public async Task Budget_review_preserves_the_video_limits_and_audits_only_requested_changes()
    {
        using var fixture = new ServiceFixture<HelpdeskSettingsService>(new UpdateHelpdeskSettingsRequestValidator());
        var store = new Store();
        var service = BudgetService(fixture, store, new FakeUnitOfWork());
        var video = Change with { VideoMaxBytes = 1024 * 1024, VideoMaxDurationSeconds = 600, VideoGrantsPerHour = 3 };
        var first = (await service.UpdateAsync(video, Ct)).Value;
        var second = (await service.UpdateAsync(Both with { DailyIncidentLimit = null, Version = first.Version }, Ct)).Value;

        Assert.Equal(video.VideoMaxBytes, second.VideoMaxBytes);
        Assert.Equal(video.VideoMaxDurationSeconds, second.VideoMaxDurationSeconds);
        Assert.Equal(video.VideoGrantsPerHour, second.VideoGrantsPerHour);
        Assert.Equal(Amount(1.01m), second.DailyClassificationBudget);
        Assert.Equal(Amount(10.25m), second.MonthlyClassificationBudget);
        Assert.Equal(2, store.Events.Count);
        using var changes = JsonDocument.Parse(store.Events[1].Changes);
        string[] budgets = ["helpdeskDailyClassificationBudget", "helpdeskMonthlyClassificationBudget"];
        Assert.Equal(budgets, changes.RootElement.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Omitted_budgets_survive_older_clients_and_zero_disables_one_limit_without_clearing_the_other()
    {
        using var fixture = new ServiceFixture<HelpdeskSettingsService>(new UpdateHelpdeskSettingsRequestValidator());
        var store = new Store { Budgets = new(Currency, Amount(4), Amount(18)) };
        var service = BudgetService(fixture, store, new FakeUnitOfWork());
        var old = (await service.UpdateAsync(Change, Ct)).Value;
        Assert.Equal(Amount(4), old.DailyClassificationBudget);
        Assert.Equal(Amount(18), old.MonthlyClassificationBudget);
        Assert.Equal(0, store.BudgetWrites);
        var daily = (await service.UpdateAsync(Change with { DailyClassificationBudget = Amount(0) }, Ct)).Value;
        Assert.Equal(Amount(0), daily.DailyClassificationBudget);
        Assert.Equal(Amount(18), daily.MonthlyClassificationBudget);
        var monthly = (await service.UpdateAsync(Change with { MonthlyClassificationBudget = Amount(0) }, Ct)).Value;
        Assert.Equal(Amount(0), monthly.DailyClassificationBudget);
        Assert.Equal(Amount(0), monthly.MonthlyClassificationBudget);
        Assert.Equal(2, store.BudgetWrites);
        Assert.Equal(3, store.Events.Count);
        using var changes = JsonDocument.Parse(store.Events[1].Changes);
        Assert.False(changes.RootElement.TryGetProperty("helpdeskMonthlyClassificationBudget", out _));
        var diff = changes.RootElement.GetProperty("helpdeskDailyClassificationBudget");
        Assert.Equal(4m, diff.GetProperty("before").GetProperty("amount").GetDecimal());
        Assert.Equal(0m, diff.GetProperty("after").GetProperty("amount").GetDecimal());
        Assert.Equal(Amount(0), (await service.GetAsync(Ct)).Value.DailyClassificationBudget);
    }

    [Fact]
    public async Task Missing_budget_adapter_or_currency_cannot_silently_accept_a_limit()
    {
        using var fixture = new ServiceFixture<HelpdeskSettingsService>(new UpdateHelpdeskSettingsRequestValidator());
        var store = new Store { Budgets = null };
        var uow = new FakeUnitOfWork();
        Assert.True((await Create(fixture, store, uow).UpdateAsync(Both, Ct)).IsFailure);
        var service = BudgetService(fixture, store, uow);
        Assert.Null((await service.GetAsync(Ct)).Value.ClassificationCurrency);
        Assert.True((await service.UpdateAsync(Both, Ct)).IsFailure);
        Assert.Empty(store.Events);
        Assert.Equal(0, uow.Commits);
        Assert.True((await service.UpdateAsync(Change, Ct)).IsSuccess);
    }

    [Fact]
    public async Task Rejected_budgets_never_mutate_settings_or_emit_an_event()
    {
        using var fixture = new ServiceFixture<HelpdeskSettingsService>(new UpdateHelpdeskSettingsRequestValidator());
        var store = new Store();
        var uow = new FakeUnitOfWork();
        var service = BudgetService(fixture, store, uow);
        var other = new Money(3, CurrencyCode.Create("EUR").Value);
        UpdateHelpdeskSettingsRequest[] invalid =
        [
            Both with { DailyClassificationBudget = Amount(-0.001m) },
            Both with { MonthlyClassificationBudget = Amount(-1m) },
            Both with { Reason = " " }, Both with { Version = null },
        ];
        foreach (var request in invalid)
            Assert.True((await service.UpdateAsync(request, Ct)).IsFailure);
        Assert.Equal(0, uow.Transactions);
        Assert.True((await service.UpdateAsync(Both with { MonthlyClassificationBudget = other }, Ct)).IsFailure);
        Assert.True((await service.UpdateAsync(Both with { DailyClassificationBudget = other, MonthlyClassificationBudget = other }, Ct)).IsFailure);
        Assert.True((await service.UpdateAsync(Both with { MonthlyClassificationBudget = Amount(999_999_999_999.995m) }, Ct)).IsFailure);
        store.Enabled = false;
        Assert.True((await service.UpdateAsync(Both, Ct)).IsFailure);
        store.Enabled = true;
        store.Precision = null;
        Assert.True((await service.UpdateAsync(Both, Ct)).IsFailure);
        Assert.Null(store.Saved);
        Assert.Empty(store.Events);
        Assert.Equal(0, uow.Commits);
        Assert.Equal(0, store.BudgetWrites);
        store.Precision = 3;
        var valid = (await service.UpdateAsync(Both with { DailyClassificationBudget = Amount(999_999_999_999.999m) }, Ct)).Value;
        Assert.Equal(Amount(999_999_999_999.999m), valid.DailyClassificationBudget);
    }

    [Fact]
    public async Task Classification_budgets_require_an_authorized_operator_even_when_reading()
    {
        using var fixture = new ServiceFixture<HelpdeskSettingsService>(new UpdateHelpdeskSettingsRequestValidator());
        Store[] denied =
        [
            new() { Allowed = false }, new() { Active = false }, new() { PlatformSessionId = null },
            new() { Access = Access.Business }, new() { IntegrationCredentialId = Guid.CreateVersion7() },
        ];
        foreach (var store in denied)
        {
            var uow = new FakeUnitOfWork();
            var service = BudgetService(fixture, store, uow);
            Assert.True((await service.GetAsync(Ct)).IsFailure);
            Assert.True((await service.UpdateAsync(Both, Ct)).IsFailure);
            Assert.Equal(0, uow.Transactions);
            Assert.Equal(0, store.BudgetReads);
            Assert.Empty(store.Events);
        }
        var revoked = new Store();
        revoked.OnRead = () => revoked.Allowed = false;
        Assert.True((await BudgetService(fixture, revoked, new FakeUnitOfWork()).GetAsync(Ct)).IsFailure);
    }

    [Fact]
    public async Task Losing_permission_session_or_actor_during_the_lock_or_catalog_read_aborts_both_changes()
    {
        using var fixture = new ServiceFixture<HelpdeskSettingsService>(new UpdateHelpdeskSettingsRequestValidator());
        Action<Store>[] changes =
        [
            s => s.Allowed = false, s => s.Active = false, s => s.UserId = Guid.CreateVersion7(),
            s => s.PlatformSessionId = Guid.CreateVersion7(), s => s.OnCatalog = () => s.Allowed = false,
        ];
        foreach (var revoke in changes)
        {
            var store = new Store { Saved = HelpdeskSettings.Create() };
            store.OnLock = () => revoke(store);
            var uow = new FakeUnitOfWork();
            var service = BudgetService(fixture, store, uow);
            Assert.True((await service.UpdateAsync(Both, Ct)).IsFailure);
            Assert.Equal(1, uow.Rollbacks);
            Assert.Equal(0, store.BudgetWrites);
            Assert.False(store.Edited);
            Assert.Equal(HelpdeskSettingsLimits.DefaultDailyIncidentLimit, store.Saved.DailyIncidentLimit);
            Assert.Empty(store.Events);
        }
    }

    private static HelpdeskSettingsService BudgetService(ServiceFixture<HelpdeskSettingsService> fixture, Store store, FakeUnitOfWork uow) =>
        new(store, store, uow, fixture.Validator, new PlatformSettingsAuditWriter(store, store, fixture.TimeProvider, store),
            fixture.TimeProvider, fixture.Logger, new HelpdeskClassificationSettingsWriter(
                new OpenRouterConnectionGuard(store, store, store), store, store));

    private sealed partial class Store : IHelpdeskClassificationSettingsRepository, ICurrencyCatalog,
        IPlatformPermissionService, IPlatformSessionService
    {
        public Guid? PlatformSessionId { get; set; } = Guid.CreateVersion7();
        public Guid? IntegrationCredentialId { get; init; }
        public bool Allowed { get; set; } = true;
        public bool Active { get; set; } = true;
        public bool Enabled { get; set; } = true;
        public int? Precision { get; set; } = 2;
        public Action? OnLock { get; set; }
        public Action? OnCatalog { get; set; }
        public Action? OnRead { get; set; }
        public HelpdeskClassificationSettingsRow? Budgets { get; set; } = new(Currency, null, null);
        public HelpdeskSettings? BudgetTarget { get; private set; }
        public int BudgetWrites { get; private set; }
        public int BudgetReads { get; private set; }

        public Task<HelpdeskClassificationSettingsRow?> ReadAsync(uint expectedVersion, CancellationToken ct)
        {
            BudgetReads++;
            Assert.Equal(Saved?.Version ?? 0, expectedVersion);
            OnRead?.Invoke();
            return Task.FromResult(Budgets);
        }

        public void Set(HelpdeskSettings locked, HelpdeskClassificationSettingsRow settings)
        {
            Assert.Equal(Expected, locked.Version);
            BudgetTarget = locked;
            BudgetWrites++;
            Budgets = settings;
        }

        public Task<CurrencyCatalogEntry?> FindAsync(string code, CancellationToken ct)
        {
            OnCatalog?.Invoke();
            Assert.Equal("USD", code);
            return Task.FromResult<CurrencyCatalogEntry?>(new(code, "840", Precision, "$", Enabled, null, []));
        }

        public Task<bool> HasPermissionAsync(Guid userId, string permission, CancellationToken ct) =>
            Task.FromResult(Allowed && userId == UserId && permission == PlatformPermissions.Settings.Manage);

        public Task<Result> CheckSessionAsync(Guid userId, Guid platformSessionId, CancellationToken ct) =>
            Task.FromResult(Active && userId == UserId && platformSessionId == PlatformSessionId
                ? Result.Success() : Result.Failure(RequestErrors.InvalidRequest));

        public Task<IReadOnlyList<CurrencyCatalogEntry>> ListAsync(CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<string>> GetPermissionsAsync(Guid userId, CancellationToken ct) => throw new NotSupportedException();
        public Task<Result<Guid>> FindValidSessionAsync(Guid userId, string browserSessionId, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<Result> RequireRecentProofAsync(CancellationToken ct) => throw new NotSupportedException();
    }
}

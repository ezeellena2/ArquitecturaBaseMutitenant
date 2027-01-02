using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;
using ArquitecturaBaseMultitenant.Application.Services.Platform;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Validation;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Helpdesk;

/// <summary>Comprueba los topes de Soporte y el control de edición del operador antes de guardar.</summary>
public sealed partial class HelpdeskSettingsServiceTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static UpdateHelpdeskSettingsRequest Change => new(25, 0, 6, 120, 400, 0, "  Ajustar   cupos  ");

    [Fact]
    public async Task Reject_incomplete_or_out_of_range_settings_before_taking_the_lock()
    {
        var validator = new UpdateHelpdeskSettingsRequestValidator();
        UpdateHelpdeskSettingsRequest[] cases =
        [
            Change with { RequestsPerHour = null }, Change with { RequestsPerHour = 101 },
            Change with { MaxCaptures = null }, Change with { MaxCaptures = -1 },
            Change with { MaxCaptureMegabytes = null }, Change with { MaxCaptureMegabytes = 11 },
            Change with { ClosedRetentionDays = null }, Change with { ClosedRetentionDays = 29 },
            Change with { InactiveRetentionDays = null }, Change with { InactiveRetentionDays = 731 },
            Change with { ClosedRetentionDays = 201, InactiveRetentionDays = 200 },
            Change with { Version = null }, Change with { Reason = "  " },
        ];
        foreach (var request in cases)
            Assert.False((await validator.ValidateAsync(request, Ct)).IsValid);
        Assert.True((await validator.ValidateAsync(Change, Ct)).IsValid);
        Assert.True((await validator.ValidateAsync(Change with { ClosedRetentionDays = 180, InactiveRetentionDays = 180 }, Ct)).IsValid);
        Assert.DoesNotContain("Ajustar", Change.ToString());
    }

    [Fact]
    public async Task Read_defaults_then_update_once_with_the_operator_reason_and_the_five_differences()
    {
        using var fixture = new ServiceFixture<HelpdeskSettingsService>(new UpdateHelpdeskSettingsRequestValidator());
        var store = new Store();
        var transaction = new FakeUnitOfWork();
        var service = Create(fixture, store, transaction);
        var defaults = await service.GetAsync(Ct);
        Assert.Equal(new HelpdeskSettingsResponse(10, 5, 5, 90, 365, 0) { VideoTools = VideoToolStatus.Missing }, defaults.Value);
        Assert.Equal(0, transaction.Transactions);
        var result = await service.UpdateAsync(Change, Ct);
        Assert.Equal(new HelpdeskSettingsResponse(25, 0, 6, 120, 400, 0) { VideoTools = VideoToolStatus.Missing }, result.Value);
        Assert.Equal(1, transaction.Commits);
        Assert.Equal(1, transaction.Transactions);
        Assert.Equal(1, store.Reads);
        Assert.Equal(0u, store.Expected);
        Assert.NotNull(store.Saved);
        Assert.Equal(0, store.Saved.MaxCaptures);
        var item = Assert.Single(store.Events);
        Assert.Equal(SecurityEventType.PlatformSettingsChanged, item.Type);
        Assert.Equal(AuditActorKind.PlatformOperator, item.ActorKind);
        Assert.Equal("Ajustar   cupos", item.Reason);
        Assert.DoesNotContain("Ajustar", item.Changes);
        using var changes = JsonDocument.Parse(item.Changes);
        Assert.Equal(5, changes.RootElement.EnumerateObject().Count());
        Assert.Equal(0, changes.RootElement.GetProperty("helpdeskMaxCaptures").GetProperty("after").GetInt32());
    }

    [Fact]
    public async Task Incident_quota_rejects_negative_limits_before_locking_and_audits_disabling_new_incidents()
    {
        using var fixture = new ServiceFixture<HelpdeskSettingsService>(new UpdateHelpdeskSettingsRequestValidator());
        var store = new Store();
        var transaction = new FakeUnitOfWork();
        var service = Create(fixture, store, transaction);
        Assert.True((await service.UpdateAsync(Change with { DailyIncidentLimit = -1 }, Ct)).IsFailure);
        Assert.Equal(0, transaction.Transactions);
        Assert.Empty(store.Events);

        var result = await service.UpdateAsync(Change with { DailyIncidentLimit = 0 }, Ct);
        Assert.Equal(0, result.Value.DailyIncidentLimit);
        Assert.Equal(1, transaction.Commits);
        using var changes = JsonDocument.Parse(Assert.Single(store.Events).Changes);
        var limit = changes.RootElement.GetProperty("helpdeskDailyIncidentLimit");
        Assert.Equal(20, limit.GetProperty("before").GetInt32());
        Assert.Equal(0, limit.GetProperty("after").GetInt32());

        var older = await service.UpdateAsync(Change with { RequestsPerHour = 26 }, Ct);
        Assert.Equal(0, older.Value.DailyIncidentLimit);
        using var edit = JsonDocument.Parse(store.Events[1].Changes);
        Assert.False(edit.RootElement.TryGetProperty("helpdeskDailyIncidentLimit", out _));
    }

    [Fact]
    public async Task Video_limits_require_whole_units_are_audited_and_survive_an_older_client()
    {
        using var fixture = new ServiceFixture<HelpdeskSettingsService>(new UpdateHelpdeskSettingsRequestValidator());
        var store = new Store();
        var transaction = new FakeUnitOfWork();
        var service = Create(fixture, store, transaction);
        const int unit = 1024 * 1024;
        foreach (var invalid in new[] { Change with { VideoMaxBytes = unit + 1 }, Change with { VideoMaxBytes = 101 * unit },
            Change with { VideoMaxDurationSeconds = 61 }, Change with { VideoMaxDurationSeconds = 660 },
            Change with { VideoGrantsPerHour = 0 }, Change with { VideoGrantsPerHour = 101 } })
            Assert.True((await service.UpdateAsync(invalid, Ct)).IsFailure);
        Assert.Equal(0, transaction.Transactions);
        var updated = await service.UpdateAsync(Change with
        {
            VideoMaxBytes = unit,
            VideoMaxDurationSeconds = 600,
            VideoGrantsPerHour = 3,
        }, Ct);
        Assert.True(updated.IsSuccess);
        using var changes = JsonDocument.Parse(Assert.Single(store.Events).Changes);
        Assert.Equal(unit, changes.RootElement.GetProperty("helpdeskVideoMaxBytes").GetProperty("after").GetInt32());
        Assert.Equal(600, changes.RootElement.GetProperty("helpdeskVideoMaxDurationSeconds").GetProperty("after").GetInt32());
        Assert.Equal(3, changes.RootElement.GetProperty("helpdeskVideoGrantsPerHour").GetProperty("after").GetInt32());
        var older = await service.UpdateAsync(Change with { RequestsPerHour = 26 }, Ct);
        Assert.Equal(unit, older.Value.VideoMaxBytes);
        Assert.Equal(600, older.Value.VideoMaxDurationSeconds);
        Assert.Equal(3, older.Value.VideoGrantsPerHour);
    }

    [Fact]
    public async Task No_writes_or_event_on_a_bad_request_and_forward_the_version_to_the_repository()
    {
        using var fixture = new ServiceFixture<HelpdeskSettingsService>(new UpdateHelpdeskSettingsRequestValidator());
        var store = new Store();
        var transaction = new FakeUnitOfWork();
        var service = Create(fixture, store, transaction);
        var invalid = await service.UpdateAsync(Change with { InactiveRetentionDays = 190, ClosedRetentionDays = 240 }, Ct);
        Assert.True(invalid.IsFailure);
        Assert.Equal(0, transaction.Transactions);
        await Assert.ThrowsAsync<ConcurrencyConflictException>(() => service.UpdateAsync(Change with { Version = 91 }, Ct));
        Assert.Equal(91u, store.Expected);
        Assert.Null(store.Saved);
        Assert.Empty(store.Events);
        Assert.Equal(0, transaction.Commits);
    }

    [Fact]
    public async Task A_concurrent_edit_at_commit_cannot_appear_as_a_success()
    {
        using var fixture = new ServiceFixture<HelpdeskSettingsService>(new UpdateHelpdeskSettingsRequestValidator());
        var store = new Store { Saved = HelpdeskSettings.Create() };
        var transaction = new FakeUnitOfWork { CommitFailure = new ConcurrencyConflictException() };
        var service = Create(fixture, store, transaction);
        await Assert.ThrowsAsync<ConcurrencyConflictException>(() => service.UpdateAsync(Change, Ct));
        Assert.True(store.Edited);
        Assert.Equal(1, transaction.Rollbacks);
    }

    private static HelpdeskSettingsService Create(ServiceFixture<HelpdeskSettingsService> fixture, Store store, FakeUnitOfWork uow) =>
        new(store, store, uow, fixture.Validator, new PlatformSettingsAuditWriter(store, store, fixture.TimeProvider, store),
            fixture.TimeProvider, fixture.Logger);

    private sealed partial class Store : IHelpdeskSettingsReader, IHelpdeskSettingsRepository, ISecurityEventRepository, ICurrentUser, IRequestInfo
    {
        public Guid? UserId { get; set; } = Guid.CreateVersion7();
        public Access? Access { get; set; } = Domain.Users.Access.Platform;
        public string? IpAddress => "192.0.2.1";
        public string? UserAgent => null;
        public List<SecurityEvent> Events { get; } = [];
        public HelpdeskSettings? Saved { get; set; }
        public uint? Expected { get; private set; }
        public int Reads { get; private set; }
        public bool Edited { get; private set; }

        public VideoToolStatus VideoTools => VideoToolStatus.Missing;

        public Task<HelpdeskSettingsResponse?> FindAsync(CancellationToken ct)
        {
            Reads++;
            return Task.FromResult<HelpdeskSettingsResponse?>(null);
        }

        public Task<HelpdeskSettings?> GetForUpdateAsync(uint expectedVersion, CancellationToken ct)
        {
            Expected = expectedVersion;
            OnLock?.Invoke();
            if ((Saved?.Version ?? 0) != expectedVersion) throw new ConcurrencyConflictException();
            return Task.FromResult(Saved);
        }

        public void Add(HelpdeskSettings row) => Saved = row;
        public void MarkUpdated(HelpdeskSettings row) => Edited = ReferenceEquals(row, Saved);
        public void Add(SecurityEvent item) => Events.Add(item);
    }
}

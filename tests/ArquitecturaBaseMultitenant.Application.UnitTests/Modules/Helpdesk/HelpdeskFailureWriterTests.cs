using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using static ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models.HelpdeskFailureAction;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Helpdesk;

/// <summary>Dos escritores sobre el mismo doble. Comprueba los cambios solicitados, no los bloqueos reales de PostgreSQL.</summary>
public sealed class HelpdeskFailureWriterTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 31, 23, 59, 59, TimeSpan.Zero));
    private readonly Repository _repository = new();
    private readonly Guid _organization = Guid.CreateVersion7();

    [Fact]
    public async Task The_same_fingerprint_has_independent_incidents_and_daily_limits_in_each_scope()
    {
        var first = Failure();
        var other = Guid.CreateVersion7();
        foreach (var scope in new Guid?[] { _organization, other, null })
        {
            var local = first with { Key = first.Key with { OrganizationId = scope } };
            Assert.Equal(Create, await ApplyAsync(local));
            Assert.Equal(QuotaExceeded, await ApplyAsync(local with { Key = new(scope, "different") }));
            Assert.Equal(Count, await ApplyAsync(local));
        }

        Assert.Equal(3, _repository.Incidents.Count);
        Assert.All(_repository.Incidents.Values, incident => Assert.Equal(2, incident.Occurrences));
        Assert.Equal(3, _repository.Created.Count);
        Assert.All(_repository.Created.Values, count => Assert.Equal(1, count));
        Assert.Equal(6, _repository.Changes.Count);
        Assert.All(_repository.Changes.Where(x => x.Action == Count), change =>
        {
            Assert.Null(change.UpdatedQuota);
            Assert.Null(change.Diagnosis);
        });
    }

    [Fact]
    public async Task A_delayed_capture_uses_the_day_it_occurred_and_the_current_limit_after_locking()
    {
        var yesterday = Failure();
        _repository.OnLock = () => _clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(Create, await ApplyAsync(yesterday));
        var saved = Assert.Single(_repository.Changes);
        Assert.Equal(yesterday.OccurredAtUtc, saved.OccurredAtUtc);
        Assert.Equal(_clock.GetUtcNow().UtcDateTime, saved.RecordedAtUtc);
        Assert.Equal(DateOnly.FromDateTime(yesterday.OccurredAtUtc), saved.UpdatedQuota!.Day);
        _repository.OnLock = null;
        Assert.Equal(QuotaExceeded, await ApplyAsync(yesterday with { Key = new(_organization, "late") }));
        Assert.Equal(Create, await ApplyAsync(Failure("today")));
        _repository.Limit = 2;
        Assert.Equal(Create, await ApplyAsync(Failure("another")));
        Assert.Equal(Count, await ApplyAsync(Failure()));
        Assert.Equal(2, _repository.Created.Count);
        Assert.Equal(3, _repository.Incidents.Count);
    }

    [Fact]
    public async Task A_late_repeat_only_counts_and_each_new_resolution_can_reopen_once_even_at_the_limit()
    {
        var original = Failure();
        Assert.Equal(Create, await ApplyAsync(original));
        for (int episode = 0; episode < 2; episode++)
        {
            var resolution = Guid.CreateVersion7();
            var key = original.Key;
            _repository.Incidents[key] = _repository.Incidents[key] with
            {
                Resolution = resolution,
                ClosedAtUtc = _clock.GetUtcNow().UtcDateTime,
            };
            Assert.Equal(Count, await ApplyAsync(original));
            _clock.Advance(TimeSpan.FromTicks(1));
            Assert.Equal(Reopen, await ApplyAsync(Failure()));
            Assert.Equal(Count, await ApplyAsync(Failure()));
            Assert.Equal(resolution, _repository.Incidents[key].ReopenedResolution);
            var reopen = Assert.Single(_repository.Changes, x => x.Action == Reopen && x.Incident.Resolution == resolution);
            Assert.Equal(resolution, reopen.Incident.ReopenedResolution);
            Assert.Null(reopen.UpdatedQuota);
        }

        Assert.Equal(7, Assert.Single(_repository.Incidents).Value.Occurrences);
        Assert.Equal(1, Assert.Single(_repository.Created).Value);
    }

    [Fact]
    public async Task A_missing_quota_wrong_incident_or_cancellation_after_lock_cannot_stage_a_change()
    {
        var failure = Failure();
        _repository.Unavailable = true;
        Assert.Equal(Reject, await ApplyAsync(failure));
        _repository.Unavailable = false;
        _repository.Incidents[failure.Key] = new(new(null, failure.Key.Fingerprint), 5, null, null, null);
        Assert.Equal(Reject, await ApplyAsync(failure));
        _repository.Incidents.Clear();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        _repository.OnLock = stop.Cancel;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            new HelpdeskFailureWriter(_repository, _clock).ApplyAsync(failure, stop.Token));
        Assert.Empty(_repository.Changes);
        Assert.Empty(_repository.Created);
    }

    [Fact]
    public async Task Capture_to_incident_keeps_only_the_platform_diagnosis_and_returns_an_action()
    {
        const string secret = "privado@example.invalid";
        var queue = new HelpdeskFailureQueue();
        using var provider = new HelpdeskFailureLoggerProvider(queue, _clock, [typeof(TimeProvider)],
            () => new HelpdeskFailureOrigin(_organization, "/orders/{id}"));
        var logger = provider.CreateLogger(typeof(TimeProvider).FullName!);
        logger.Log(LogLevel.Error, new EventId(42, secret), secret, new InvalidOperationException(secret),
            (state, _) => state);
        Assert.True(queue.TryRead(out var failure));
        Assert.Equal(Create, await ApplyAsync(failure));
        var change = Assert.Single(_repository.Changes);
        Assert.Equal(new HelpdeskFailureDiagnosis(typeof(TimeProvider).FullName!, 42,
            typeof(InvalidOperationException).FullName), change.Diagnosis);
        Assert.DoesNotContain(secret, JsonSerializer.Serialize(change));
        Assert.DoesNotContain(failure.Key.Fingerprint, change.ToString());
    }

    private HelpdeskFailure Failure(string fingerprint = "same") =>
        new(new(_organization, fingerprint), _clock.GetUtcNow().UtcDateTime, "source", 42, null, null);

    private Task<HelpdeskFailureAction> ApplyAsync(HelpdeskFailure failure) =>
        new HelpdeskFailureWriter(_repository, _clock).ApplyAsync(failure, Ct);

    /// <summary>Simula lecturas sucesivas bajo bloqueo y aplica juntas las partes de cada cambio.</summary>
    private sealed class Repository : IHelpdeskFailureRepository
    {
        public Dictionary<HelpdeskFailureKey, HelpdeskFailureIncident> Incidents { get; } = [];
        public Dictionary<(Guid?, DateOnly), int> Created { get; } = [];
        public List<HelpdeskFailureWrite> Changes { get; } = [];
        public int Limit { get; set; } = 1;
        public bool Unavailable { get; set; }
        public Action? OnLock { get; set; }

        public Task<(HelpdeskFailureQuota? Quota, HelpdeskFailureIncident? Incident)> LockAsync(
            HelpdeskFailureKey key, DateOnly day, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            OnLock?.Invoke();
            var scope = key.OrganizationId;
            HelpdeskFailureQuota? quota = Unavailable ? null : new(scope, day, Created.GetValueOrDefault((scope, day)), Limit);
            return Task.FromResult((quota, Incidents.GetValueOrDefault(key)));
        }

        public void Stage(HelpdeskFailureWrite change)
        {
            Changes.Add(change);
            Incidents[change.Incident.Key] = change.Incident;
            if (change.UpdatedQuota is { } quota) Created[(quota.OrganizationId, quota.Day)] = quota.Created;
        }
    }
}

using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Organization;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Tenancy;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Helpdesk;

/// <summary>Cola y ámbitos reales con escritura simulada. Ningún caso registra la captura en la aplicación.</summary>
public sealed class HelpdeskFailurePumpTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private readonly HelpdeskFailureQueue queue = new();
    private readonly FakeTimeProvider clock = new();
    private readonly Store store = new();

    [Fact]
    public async Task A_repeat_reopens_only_its_own_resolution_once_through_fresh_scopes()
    {
        await using var services = Services();
        var pump = Pump(services);
        var a = Capture(Guid.CreateVersion7());
        var b = Capture(Guid.CreateVersion7());
        var global = Capture(null);
        foreach (var failure in new[] { a, b, global })
        {
            queue.Write(failure);
            await pump.ProcessNextAsync(Ct);
        }
        var resolution = Guid.CreateVersion7();
        store.Rows[a.Key] = store.Rows[a.Key] with { ClosedAtUtc = a.OccurredAtUtc, Resolution = resolution };
        clock.Advance(TimeSpan.FromSeconds(1));
        foreach (var failure in new[] { a, b, global, a })
        {
            queue.Write(failure with { OccurredAtUtc = clock.GetUtcNow().UtcDateTime });
            await pump.ProcessNextAsync(Ct);
        }
        Assert.Equal(3, store.Rows.Count);
        Assert.Equal((3L, 2L, 2L), (store.Rows[a.Key].Occurrences, store.Rows[b.Key].Occurrences, store.Rows[global.Key].Occurrences));
        Assert.Equal(resolution, Assert.Single(store.Reopened).ReopenedResolution);
        Assert.Equal(7, store.Scopes.Distinct().Count());
        Assert.All(store.Scopes, scope => Assert.Null(scope.TenantId));
        Assert.Equal(0, queue.Dropped);
    }

    [Fact]
    public async Task Suppression_spans_await_and_failure_then_the_next_capture_still_runs()
    {
        using var provider = new HelpdeskFailureLoggerProvider(queue, clock, [typeof(TimeProvider)],
            () => new(null, null), [typeof(InvalidOperationException)]);
        var logger = provider.CreateLogger(typeof(TimeProvider).FullName!);
        await using var services = Services();
        var pump = Pump(services);
        store.BeforeWrite = () =>
        {
            ExceptionLog.Write(logger, "nested", new InvalidOperationException("privado@ejemplo.test"));
            throw new InvalidOperationException();
        };
        queue.Write(Capture(null));
        await pump.ProcessNextAsync(Ct);
        Assert.Equal(1, queue.Dropped);
        Assert.False(queue.Suppressed);
        Assert.False(queue.TryRead(out _));
        store.BeforeWrite = null;
        ExceptionLog.Write(logger, "outside", new InvalidOperationException());
        await pump.ProcessNextAsync(Ct);
        Assert.Single(store.Rows);
        Assert.Equal(1, queue.Dropped);
    }

    [Fact]
    public async Task Maintenance_invalid_scope_and_exhausted_quota_do_not_turn_into_global_incidents()
    {
        await using var services = Services();
        var pump = Pump(services);
        var a = Capture(Guid.CreateVersion7());
        store.Unavailable = a.Key.OrganizationId;
        queue.Write(a);
        queue.Write(Capture(Guid.Empty));
        await pump.ProcessNextAsync(Ct);
        await pump.ProcessNextAsync(Ct);
        Assert.Empty(store.Scopes);
        store.Unavailable = null;
        queue.Write(a);
        queue.Write(a with { Key = new(a.Key.OrganizationId, "other") });
        await pump.ProcessNextAsync(Ct);
        await pump.ProcessNextAsync(Ct);
        Assert.Equal(a.Key, Assert.Single(store.Rows).Key);
        Assert.Equal(3, queue.Dropped);
    }

    [Fact]
    public async Task Cancellation_counts_only_the_capture_already_taken_and_restores_suppression()
    {
        await using var services = Services();
        var pump = Pump(services);
        using var source = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        store.BeforeWrite = source.Cancel;
        queue.Write(Capture(null));
        var next = Capture(Guid.CreateVersion7());
        queue.Write(next);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pump.ProcessNextAsync(source.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pump.ProcessNextAsync(source.Token));
        Assert.False(queue.Suppressed);
        Assert.Empty(store.Rows);
        Assert.Equal(1, queue.Dropped);
        Assert.True(queue.TryRead(out var pending));
        Assert.Equal(next, pending);
    }

    private HelpdeskFailure Capture(Guid? org) =>
        new(new(org, "same"), clock.GetUtcNow().UtcDateTime, "source", 12, null, null);

    private HelpdeskFailurePump Pump(ServiceProvider services) =>
        new(queue, new TenantJobRunner(services.GetRequiredService<IServiceScopeFactory>(), NullLogger<TenantJobRunner>.Instance));

    private ServiceProvider Services() => new ServiceCollection()
        .AddScoped<ITenantScope>(_ => new TenantContext())
        .AddSingleton<ITenantAvailability>(store)
        .AddScoped<IHelpdeskFailureService>(sp =>
            new Consumer((TenantContext)sp.GetRequiredService<ITenantScope>(), store, new(store, clock)))
        .BuildServiceProvider(validateScopes: true);

    private sealed class Consumer(TenantContext tenant, Store store, HelpdeskFailureWriter writer) : IHelpdeskFailureService
    {
        public async Task<Result<HelpdeskFailureAction>> ConsumeAsync(HelpdeskFailure failure, CancellationToken ct)
        {
            store.Scopes.Add(tenant);
            Assert.Equal(failure.Key.OrganizationId, tenant.TenantId);
            await Task.Yield();
            store.BeforeWrite?.Invoke();
            return await writer.ApplyAsync(failure, ct);
        }
    }

    private sealed class Store : IHelpdeskFailureRepository, ITenantAvailability
    {
        public Guid? Unavailable { get; set; }
        public Action? BeforeWrite { get; set; }
        public List<TenantContext> Scopes { get; } = [];
        public List<HelpdeskFailureIncident> Reopened { get; } = [];
        public Dictionary<HelpdeskFailureKey, HelpdeskFailureIncident> Rows { get; } = [];

        public Task<TenantAvailability> GetAsync(Guid tenantId, CancellationToken cancellationToken) =>
            Task.FromResult(tenantId == Unavailable ? new(TenantAvailabilityState.Maintenance, 0) : TenantAvailability.Always);

        public Task<(HelpdeskFailureQuota? Quota, HelpdeskFailureIncident? Incident)> LockAsync(
            HelpdeskFailureKey key, DateOnly day, CancellationToken ct)
        {
            var used = Rows.Keys.Count(k => k.OrganizationId == key.OrganizationId);
            return Task.FromResult<(HelpdeskFailureQuota?, HelpdeskFailureIncident?)>(
                (new(key.OrganizationId, day, used, 1), Rows.GetValueOrDefault(key)));
        }

        public void Stage(HelpdeskFailureWrite change)
        {
            Rows[change.Incident.Key] = change.Incident;
            if (change.Action == HelpdeskFailureAction.Reopen) Reopened.Add(change.Incident);
        }
    }
}

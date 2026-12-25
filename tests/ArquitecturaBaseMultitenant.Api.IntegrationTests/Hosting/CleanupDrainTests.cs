using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Hosting;

/// <summary>KAN-711: una limpieza atrasada se corta por tiempo y todas sus colas avanzan antes del corte.</summary>
public sealed class CleanupDrainTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_backlog_stops_at_the_budget_after_every_lane_made_progress()
    {
        var clock = new FakeTimeProvider();
        var batches = new int[3];
        CleanupLane Endless(int lane) => _ =>
        {
            batches[lane]++;
            clock.Advance(CleanupDrain.Budget / 2);
            return Task.FromResult(true);
        };

        var finished = await CleanupDrain.RunAsync(clock, [Endless(0), Endless(1), Endless(2)], Ct);

        Assert.False(finished);
        Assert.Equal([1, 1, 1], batches);
    }

    [Fact]
    public async Task Without_a_backlog_every_lane_runs_until_it_is_empty()
    {
        var left = new[] { 3, 1 };
        CleanupLane Lane(int lane) => _ => Task.FromResult(--left[lane] > 0);

        Assert.True(await CleanupDrain.RunAsync(new FakeTimeProvider(), [Lane(0), Lane(1)], Ct));
        Assert.Equal([0, 0], left);
    }

    [Fact]
    public async Task A_failing_lane_is_reported_and_does_not_stop_the_others()
    {
        var failures = new List<Exception>();
        var done = 0;

        Assert.True(await CleanupDrain.RunAsync(new FakeTimeProvider(),
            [_ => throw new IOException("lane"), _ => Task.FromResult(++done < 3)], Ct, failures.Add));

        Assert.IsType<IOException>(Assert.Single(failures));
        Assert.Equal(3, done);
    }

    [Fact]
    public async Task Running_all_the_lanes_leaves_the_run_failed_only_after_the_others_finished()
    {
        var others = new List<Exception>();
        var done = 0;

        await Assert.ThrowsAsync<IOException>(() => CleanupDrain.RunAllAsync(new FakeTimeProvider(),
            [_ => throw new IOException("first"), _ => throw new TimeoutException("second"), _ => Task.FromResult(++done < 3)],
            others.Add, Ct));

        Assert.IsType<TimeoutException>(Assert.Single(others));
        Assert.Equal(3, done);
    }

    [Fact]
    public async Task A_failing_discovery_does_not_stop_the_other_lanes_and_leaves_the_run_failed()
    {
        await using var services = new ServiceCollection().BuildServiceProvider();
        var runner = new TenantJobRunner(services.GetRequiredService<IServiceScopeFactory>(), NullLogger<TenantJobRunner>.Instance);
        var done = 0;
        CleanupLane[] lanes =
        [
            .. await runner.DiscoverLanesAsync((_, _) => throw new IOException("discovery"), (_, _) => Task.FromResult(false), Ct),
            _ => Task.FromResult(++done < 3),
        ];

        await Assert.ThrowsAsync<IOException>(() => CleanupDrain.RunAllAsync(new FakeTimeProvider(), lanes, _ => { }, Ct));

        Assert.Equal(3, done);
    }

    [Fact]
    public async Task A_run_cancelled_after_a_failure_still_reports_that_failure()
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        var reported = new List<Exception>();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => CleanupDrain.RunAllAsync(new FakeTimeProvider(),
            [
                _ => throw new IOException("first"),
                async _ =>
                {
                    await stop.CancelAsync();
                    return true;
                },
            ], reported.Add, stop.Token));

        Assert.IsType<IOException>(Assert.Single(reported));
    }

    [Fact]
    public async Task The_notification_cleanup_logs_what_it_removed_even_if_a_later_batch_fails()
    {
        await using var services = new ServiceCollection()
            .AddSingleton<INotificationService>(new FailsOnTheSecondBatch())
            .BuildServiceProvider();
        var log = new FakeLogger<NotificationReadCleanupJob>();
        var job = new NotificationReadCleanupJob(services.GetRequiredService<IServiceScopeFactory>(), new FakeTimeProvider(), log);

        await Assert.ThrowsAsync<IOException>(() => job.RunAsync(Ct));

        Assert.Contains("1000", Assert.Single(log.Collector.GetSnapshot()).Message, StringComparison.Ordinal);
    }

    private sealed class FailsOnTheSecondBatch : INotificationService
    {
        private int _batches;

        public Task<Result<int>> CleanupExpiredReadsAsync(CancellationToken cancellationToken) =>
            _batches++ == 0 ? Task.FromResult(Result.Success(1000)) : throw new IOException("second batch");

        public Task<Result<NotificationListResponse>> ListAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<Result> MarkReadAsync(string id, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}

using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Domain.Platform;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Time.Testing;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Hosting;

/// <summary>KAN-711: una limpieza atrasada se corta por tiempo y todas sus colas avanzan antes del corte.</summary>
public sealed class CleanupDrainTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void Scheduled_jobs_report_their_outcome_to_the_dispatcher()
    {
        var method = typeof(ArquitecturaBaseMultitenant.Infrastructure.Scheduling.IScheduledJob).GetMethod("RunAsync");
        Assert.NotNull(method);
        Assert.Equal(typeof(Task<ScheduledJobResult>), method.ReturnType);
    }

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

    /// <summary>
    /// Quien recupera repite la corrida solo por un corte de la base: si otra falla llegó antes, el corte no puede quedar tapado. Las que no
    /// salen igual se informan.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_database_cut_comes_out_even_next_to_another_failure(bool cutComesFirst)
    {
        var bug = new InvalidOperationException("bug");
        var cut = new InvalidOperationException("EF", new NpgsqlException("down", new IOException()));
        Exception[] failures = cutComesFirst ? [cut, bug] : [bug, cut];
        var others = new List<Exception>();

        var thrown = await Assert.ThrowsAsync<InvalidOperationException>(() => CleanupDrain.RunAllAsync(new FakeTimeProvider(),
            [.. failures.Select(failure => (CleanupLane)(_ => throw failure))], others.Add, Ct));

        Assert.Same(cut, thrown);
        Assert.Same(bug, Assert.Single(others));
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

    private static TenantJobRunner Runner(IServiceProvider services) =>
        new(services.GetRequiredService<IServiceScopeFactory>(), NullLogger<TenantJobRunner>.Instance);

    private sealed class NoExpiredHistory : INoticeHistoryService
    {
        public Task<Result<NoticeEntryListResponse>> ListAsync(ListNoticeEntriesRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<Result<NoticeEntryResponse>> GetAsync(string id, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<Result> SetSavedAsync(string id, bool saved, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<Result<IReadOnlyList<Guid>>> ListOrganizationsWithExpiredAsync(CancellationToken cancellationToken) =>
            Task.FromResult(Result.Success<IReadOnlyList<Guid>>([]));
        public Task<Result<int>> CleanupExpiredAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    [Fact]
    public async Task A_rejected_notification_batch_retains_the_count_of_the_previous_batch()
    {
        await using var services = new ServiceCollection()
            .AddSingleton<INoticeHistoryService, NoExpiredHistory>().AddSingleton<INotificationService>(new Reads(batch => batch == 1
                ? Result.Success(7)
                : Result.Failure<int>(Error.Failure("Test.Reads.Failure", "Failure"))))
            .BuildServiceProvider();
        var job = new NotificationReadCleanupJob(services.GetRequiredService<IServiceScopeFactory>(), Runner(services),
            new FakeTimeProvider(), NullLogger<NotificationReadCleanupJob>.Instance);

        Assert.Equal(new ScheduledJobResult(JobRunOutcome.Partial, JobRunReason.ScopesFailed, 1, Affected: 7), await job.RunAsync(Ct));
    }

    [Fact]
    public async Task The_notification_cleanup_logs_what_it_removed_even_if_a_later_batch_fails()
    {
        await using var services = new ServiceCollection()
            .AddSingleton<INoticeHistoryService, NoExpiredHistory>().AddSingleton<INotificationService>(new Reads(batch => batch == 1 ? 1000 : throw new IOException("second batch")))
            .BuildServiceProvider();
        var log = new FakeLogger<NotificationReadCleanupJob>();
        var job = new NotificationReadCleanupJob(services.GetRequiredService<IServiceScopeFactory>(), Runner(services), new FakeTimeProvider(), log);

        await Assert.ThrowsAsync<IOException>(() => job.RunAsync(Ct));

        Assert.Contains("1000", Assert.Single(log.Collector.GetSnapshot()).Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(100, true)]
    public async Task A_cleanup_that_runs_out_of_time_says_so_instead_of_looking_finished(int batches, bool warns)
    {
        var clock = new FakeTimeProvider();
        await using var services = new ServiceCollection().AddSingleton<INoticeHistoryService, NoExpiredHistory>().AddSingleton<INotificationService>(new Reads(batch =>
        {
            clock.Advance(CleanupDrain.Budget / 2);
            return batch > batches ? 0 : 1000;
        })).BuildServiceProvider();
        var log = new FakeLogger<NotificationReadCleanupJob>();

        var result = await new NotificationReadCleanupJob(services.GetRequiredService<IServiceScopeFactory>(), Runner(services), clock, log).RunAsync(Ct);

        Assert.Equal(warns ? JobRunOutcome.Partial : JobRunOutcome.Completed, result.Outcome);
        Assert.Equal(warns, result.HasPendingWork);
        Assert.Equal(warns ? 2000L : 1000L, result.Affected);
        Assert.Equal(warns, log.Collector.GetSnapshot().Any(entry =>
            entry.Level == LogLevel.Warning && entry.Message.Contains(NotificationReadCleanupJob.Id, StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Scheduled_lanes_report_a_failure_even_when_the_budget_also_runs_out()
    {
        var clock = new FakeTimeProvider();
        var progress = new CleanupProgress();
        CleanupLane unfinished = _ =>
        {
            progress.Affected++;
            clock.Advance(CleanupDrain.Budget);
            return Task.FromResult(true);
        };
        var finished = await CleanupDrain.RunScheduledAsync(clock, [unfinished, _ => throw new IOException(), unfinished],
            progress, NullLogger.Instance, "test.cleanup", Ct);

        Assert.Equal(new ScheduledJobResult(JobRunOutcome.Partial, JobRunReason.ScopesFailed, 1, true, 2), progress.Finish(finished));
    }

    [Fact]
    public async Task Running_all_the_lanes_tells_whether_work_was_left()
    {
        var clock = new FakeTimeProvider();
        CleanupLane endless = _ =>
        {
            clock.Advance(CleanupDrain.Budget);
            return Task.FromResult(true);
        };

        Assert.False(await CleanupDrain.RunAllAsync(clock, [endless], _ => { }, Ct));
        Assert.True(await CleanupDrain.RunAllAsync(clock, [_ => Task.FromResult(false)], _ => { }, Ct));
    }

    private sealed class Reads(Func<int, Result<int>> removed) : INotificationService
    {
        private int _batches;

        public Task<Result<int>> CleanupExpiredReadsAsync(CancellationToken cancellationToken) =>
            Task.FromResult(removed(++_batches));

        public Task<Result<NotificationListResponse>> ListAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<Result> MarkReadAsync(string id, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}

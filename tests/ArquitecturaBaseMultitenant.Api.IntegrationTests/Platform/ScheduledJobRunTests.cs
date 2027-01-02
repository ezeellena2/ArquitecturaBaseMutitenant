using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Platform;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Scheduling;
using Hangfire;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Platform;

/// <summary>El historial de Plataforma conserva cada ejecución y acota la limpieza por final de corrida.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class ScheduledJobRunTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_runtime_role_can_record_read_finish_and_expire_runs()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.True(await db.Database.SqlQuery<bool>($"""
            SELECT EXISTS (
                SELECT 1 FROM pg_catalog.pg_class c
                WHERE c.oid = to_regclass('platform."ScheduledJobRuns"')
                  AND has_table_privilege(current_user, c.oid, 'INSERT')
                  AND has_table_privilege(current_user, c.oid, 'SELECT')
                  AND has_table_privilege(current_user, c.oid, 'UPDATE')
                  AND has_table_privilege(current_user, c.oid, 'DELETE')
            ) AS "Value"
            """).SingleAsync(Ct));
    }

    [Fact]
    public async Task A_second_finish_does_not_overwrite_the_counts_or_outcome_of_the_first_one()
    {
        const string jobId = "tests.run-counts";
        var number = await StartAsync(factory.Services, jobId);
        Assert.True(number > 0);
        var opened = await FindAsync(factory.Services, number);
        Assert.Equal(jobId, opened.JobId);
        Assert.Equal(JobRunOrigin.Scheduled, opened.Origin);
        Assert.Equal(JobRunOutcome.Running, opened.Outcome);
        Assert.NotNull(opened.StartedAtUtc);
        Assert.Null(opened.FinishedAtUtc);
        Assert.Null(opened.RequestedAtUtc);
        Assert.Null(opened.SecurityEventId);

        var partial = new ScheduledJobResult(JobRunOutcome.Partial, JobRunReason.ScopesFailed,
            FailedScopes: 2, HasPendingWork: true, Affected: 4_000_000_000L);
        await FinishAsync(factory.Services, number, partial);
        var finished = await FindAsync(factory.Services, number);
        Assert.NotNull(finished.FinishedAtUtc);
        Assert.Equal(opened.StartedAtUtc, finished.StartedAtUtc);

        await FinishAsync(factory.Services, number, new ScheduledJobResult(JobRunOutcome.Completed));
        var repeated = await FindAsync(factory.Services, number);
        Assert.Equal(finished.FinishedAtUtc, repeated.FinishedAtUtc);
        Assert.Equal(JobRunOutcome.Partial, repeated.Outcome);
        Assert.Equal(JobRunReason.ScopesFailed, repeated.Reason);
        Assert.Equal(2, repeated.FailedScopes);
        Assert.True(repeated.HasPendingWork);
        Assert.Equal(4_000_000_000L, repeated.Affected);
    }

    [Fact]
    public async Task An_overlap_records_a_separate_skip_without_finishing_the_running_job()
    {
        const string jobId = "tests.overlap";
        var running = await StartAsync(factory.Services, jobId);
        var locks = Assert.IsType<ScheduledJobStorage>(factory.Services.GetRequiredService<JobStorage>()).Locks;
        using var lease = locks.TryAcquire(jobId);
        Assert.NotNull(lease);
        using var overlap = locks.TryAcquire(jobId, recordOverlap: true);
        Assert.Null(overlap);

        await using var reader = factory.Services.CreateAsyncScope();
        var rows = await Runs(reader.ServiceProvider).Where(row => row.JobId == jobId)
            .OrderBy(row => row.Number).ToArrayAsync(Ct);
        Assert.Equal(2, rows.Length);
        Assert.Equal(running, rows[0].Number);
        Assert.Equal(JobRunOutcome.Running, rows[0].Outcome);
        Assert.Null(rows[0].FinishedAtUtc);
        Assert.True(rows[1].Number > running);
        Assert.Equal(JobRunOutcome.Skipped, rows[1].Outcome);
        Assert.Equal(JobRunReason.AlreadyRunning, rows[1].Reason);
        Assert.NotNull(rows[1].FinishedAtUtc);
    }

    [Fact]
    public async Task Starting_again_interrupts_only_the_previous_open_run_of_the_same_job()
    {
        const string jobId = "tests.restart";
        var first = await StartAsync(factory.Services, jobId);
        var other = await StartAsync(factory.Services, "tests.unrelated");
        var second = await StartAsync(factory.Services, jobId);
        Assert.True(second > other && other > first);

        // La primera copia reaparece después de perder su bloqueo. Su final ya no puede cambiar el historial.
        await FinishAsync(factory.Services, first, new ScheduledJobResult(JobRunOutcome.Completed));
        var interrupted = await FindAsync(factory.Services, first);
        Assert.Equal(JobRunOutcome.Failed, interrupted.Outcome);
        Assert.Equal(JobRunReason.Interrupted, interrupted.Reason);
        Assert.NotNull(interrupted.FinishedAtUtc);
        Assert.Null((await FindAsync(factory.Services, other)).FinishedAtUtc);
        Assert.Null((await FindAsync(factory.Services, second)).FinishedAtUtc);
    }

    [Fact]
    public async Task Each_finish_expires_at_most_five_hundred_closed_runs_strictly_older_than_ninety_days()
    {
        // La limpieza es global. Esta copia no comparte historial ni reloj con otras pruebas.
        await using var isolated = new ApiFactory { BackgroundJobs = false, ManualDispatch = true };
        await isolated.InitializeAsync();
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero));
        await using var host = isolated.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddSingleton<TimeProvider>(clock)));
        var root = host.Services;
        var completed = new ScheduledJobResult(JobRunOutcome.Completed);
        var unfinished = await StartAsync(root, "tests.open");
        var boundary = await StartAsync(root, "tests.boundary");
        clock.Advance(TimeSpan.FromDays(1));
        await FinishAsync(root, boundary, completed);
        await SeedExpiredAsync(root, boundary);
        clock.Advance(TimeSpan.FromDays(90));

        await using var reader = root.CreateAsyncScope();
        var runs = Runs(reader.ServiceProvider);
        var expired = runs.Where(row => row.JobId == "tests.expired");
        var first = await StartAsync(root, "tests.sweeper");
        Assert.Equal(501, await expired.CountAsync(Ct));
        await FinishAsync(root, first, completed);
        Assert.Equal(1, await expired.CountAsync(Ct));
        var second = await StartAsync(root, "tests.sweeper");
        await FinishAsync(root, second, completed);
        Assert.False(await expired.AnyAsync(Ct));
        Assert.Null((await FindAsync(root, unfinished)).FinishedAtUtc);
        Assert.Equal(clock.GetUtcNow().UtcDateTime.AddDays(-90), (await FindAsync(root, boundary)).FinishedAtUtc);
    }

    private static async Task SeedExpiredAsync(IServiceProvider root, long boundary)
    {
        await using var scope = root.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var work = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var result = await work.ExecuteInTransactionAsync(async ct =>
        {
            var inserted = await db.Database.ExecuteSqlAsync($"""
                INSERT INTO platform."ScheduledJobRuns"
                    ("JobId", "Origin", "StartedAtUtc", "FinishedAtUtc", "Outcome", "HasPendingWork")
                SELECT 'tests.expired', "Origin", "StartedAtUtc", "FinishedAtUtc" - interval '1 second', "Outcome", "HasPendingWork"
                FROM platform."ScheduledJobRuns" CROSS JOIN generate_series(1, 501)
                WHERE "Number" = {boundary}
                """, ct);
            return Result.Success(inserted);
        }, CommitPolicy.OnSuccess, Ct);
        Assert.Equal(501, result.Value);
    }

    private static async Task<long> StartAsync(IServiceProvider root, string jobId)
    {
        await using var scope = root.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<IScheduledJobRunService>();
        var started = await service.StartAsync(jobId, Ct);
        Assert.True(started.IsSuccess);
        return started.Value.Number;
    }

    private static async Task FinishAsync(IServiceProvider root, long number, ScheduledJobResult result)
    {
        await using var scope = root.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<IScheduledJobRunService>();
        Assert.True((await service.FinishAsync(number, result, Ct)).IsSuccess);
    }

    private static IQueryable<ScheduledJobRun> Runs(IServiceProvider services) =>
        services.GetRequiredService<ApplicationDbContext>().Set<ScheduledJobRun>().AsNoTracking();

    private static async Task<ScheduledJobRun> FindAsync(IServiceProvider root, long number)
    {
        await using var scope = root.CreateAsyncScope();
        return await Runs(scope.ServiceProvider).SingleAsync(row => row.Number == number, Ct);
    }
}

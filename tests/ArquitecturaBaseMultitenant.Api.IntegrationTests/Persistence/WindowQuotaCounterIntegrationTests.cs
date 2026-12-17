using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Common.Quotas;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Quotas;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Persistence;

[Collection(ApiTestGroup.Name)]
public sealed class WindowQuotaCounterIntegrationTests(ApiFactory factory)
{
    private static readonly DateTimeOffset Now = new(2026, 12, 12, 14, 29, 0, TimeSpan.Zero);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Rejecting_a_batch_preserves_each_bucket_and_returns_the_longest_wait()
    {
        await using var host = Replica(new FakeTimeProvider(Now));
        var tenantId = await TenantAsync();
        var shortBucket = Bucket(host, 'a', 1, false);
        var longBucket = Bucket(host, 'b', 1);
        var freeBucket = Bucket(host, 'c', 1);
        Assert.True((await ReserveAsync(host, tenantId, [longBucket, shortBucket])).Admitted);

        var rejected = await ReserveAsync(host, tenantId, [shortBucket, freeBucket, longBucket]);
        Assert.False(rejected.Admitted);
        Assert.Equal([shortBucket.Key, longBucket.Key], rejected.Full);
        Assert.Equal((int)(longBucket.ExpiresAtUtc - Now.UtcDateTime).TotalSeconds, rejected.RetryAfterSeconds);
        Assert.True((await ReserveAsync(host, tenantId, [freeBucket])).Admitted);
    }

    [Fact]
    public async Task Replicas_compete_for_the_same_capacity_without_redis_even_with_reverse_order()
    {
        await using var first = Replica(new FakeTimeProvider(Now));
        await using var second = Replica(new FakeTimeProvider(Now));
        var tenantId = await TenantAsync();
        var contact = Bucket(first, 'a', 1);
        var organization = Bucket(first, 'b', 1);
        var results = await Task.WhenAll(
            ReserveAsync(first, tenantId, [contact, organization]),
            ReserveAsync(second, tenantId, [organization, contact]));

        Assert.Single(results, result => result.Admitted);
        Assert.Equal(2, Assert.Single(results, result => !result.Admitted).Full.Count);
    }

    [Fact]
    public async Task Runtime_rls_keeps_equal_keys_in_two_organizations_separate()
    {
        await using var host = Replica(new FakeTimeProvider(Now));
        var first = await TenantAsync();
        var second = await TenantAsync();
        var bucket = Bucket(host, 'a', 1);
        Assert.True((await ReserveAsync(host, first, [bucket])).Admitted);
        Assert.True((await ReserveAsync(host, second, [bucket])).Admitted);

        await InScopeAsync(host, first, async (services, ct) =>
        {
            var db = services.GetRequiredService<ApplicationDbContext>();
            var count = await db.Database.SqlQuery<int>($"""
                SELECT "Count" AS "Value" FROM tenant."WindowQuotaCounters" WHERE "TenantId" = {second}
                """).ToListAsync(ct);
            Assert.Empty(count);
            var affected = await db.Database.ExecuteSqlAsync($"""
                UPDATE tenant."WindowQuotaCounters" SET "Count" = 0 WHERE "TenantId" = {second}
                """, ct);
            Assert.Equal(0, affected);
            return Result.Success();
        });
        Assert.False((await ReserveAsync(host, second, [bucket])).Admitted);
    }

    [Fact]
    public async Task Amount_validation_and_a_rejected_increment_near_the_integer_ceiling_keep_counts_exact()
    {
        await using var host = Replica(new FakeTimeProvider(Now));
        var tenantId = await TenantAsync();
        var bucket = Bucket(host, 'a', int.MaxValue);
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => ReserveAsync(host, tenantId, [bucket], 0));
        await Assert.ThrowsAsync<ArgumentException>(() => ReserveAsync(host, tenantId, [bucket, bucket]));
        Assert.True((await ReserveAsync(host, tenantId, [bucket], int.MaxValue - 1)).Admitted);
        Assert.False((await ReserveAsync(host, tenantId, [bucket], 2)).Admitted);
        Assert.True((await ReserveAsync(host, tenantId, [bucket])).Admitted);
        Assert.False((await ReserveAsync(host, tenantId, [bucket])).Admitted);
    }

    [Fact]
    public async Task Release_returns_the_exact_amount_and_rollback_preserves_the_owners_reservation()
    {
        await using var host = Replica(new FakeTimeProvider(Now));
        var tenantId = await TenantAsync();
        var first = Bucket(host, 'a', 3);
        var second = Bucket(host, 'b', 3);
        await Assert.ThrowsAsync<OperationCanceledException>(() => InScopeAsync<Result>(host, tenantId, async (services, ct) =>
        {
            var reserved = await services.GetRequiredService<IWindowQuotaCounter>().TryReserveAsync([first, second], 3, ct);
            Assert.True(reserved.Admitted);
            throw new OperationCanceledException();
        }));
        Assert.True((await ReserveAsync(host, tenantId, [first, second], 3)).Admitted);
        await Assert.ThrowsAsync<OperationCanceledException>(() => InScopeAsync<Result>(host, tenantId, async (services, ct) =>
        {
            await services.GetRequiredService<IWindowQuotaCounter>().ReleaseAsync([second.Key, first.Key], 2, ct);
            throw new OperationCanceledException();
        }));
        Assert.False((await ReserveAsync(host, tenantId, [first, second])).Admitted);
        await ReleaseAsync(host, tenantId, [second.Key, first.Key], 2);
        Assert.False((await ReserveAsync(host, tenantId, [first, second], 3)).Admitted);
        Assert.True((await ReserveAsync(host, tenantId, [first, second], 2)).Admitted);
    }

    [Fact]
    public async Task The_same_civil_date_keeps_its_count_until_the_new_organizations_midnight()
    {
        var clock = new FakeTimeProvider(Now);
        await using var host = Replica(clock);
        var tenantId = await TenantAsync();
        var initial = Bucket(host, 'a', 1, timeZoneId: "UTC");
        Assert.True((await ReserveAsync(host, tenantId, [initial])).Admitted);

        var changedZone = Bucket(host, 'a', 1);
        Assert.Equal(initial.Key, changedZone.Key);
        Assert.False((await ReserveAsync(host, tenantId, [changedZone])).Admitted);

        clock.SetUtcNow(new DateTimeOffset(initial.ExpiresAtUtc));
        Assert.False((await ReserveAsync(host, tenantId, [Bucket(host, 'a', 1)])).Admitted);
        clock.SetUtcNow(new DateTimeOffset(changedZone.ExpiresAtUtc));
        Assert.True((await ReserveAsync(host, tenantId, [Bucket(host, 'a', 1)])).Admitted);
    }

    [Fact]
    public async Task Scheduled_cleanup_purges_expired_buckets_and_a_late_release_keeps_the_new_window_intact()
    {
        var clock = new FakeTimeProvider(Now);
        await using var host = Replica(clock);
        var tenantId = await TenantAsync();
        var activeTenant = await TenantAsync();
        var oldBucket = Bucket(host, 'a', 1, false);
        var active = Bucket(host, 'b', 1);
        Assert.True((await ReserveAsync(host, tenantId, [oldBucket])).Admitted);
        Assert.True((await ReserveAsync(host, activeTenant, [active])).Admitted);

        clock.Advance(TimeSpan.FromMinutes(1));
        var nextBucket = Bucket(host, 'a', 1, false);
        Assert.True((await ReserveAsync(host, tenantId, [nextBucket])).Admitted);
        await using (var scope = host.Services.CreateAsyncScope())
        {
            var due = await scope.ServiceProvider.GetRequiredService<IWindowQuotaCounterRepository>()
                .ListOrganizationsWithExpiredAsync(clock.GetUtcNow().UtcDateTime, Ct);
            Assert.Contains(tenantId, due);
            Assert.DoesNotContain(activeTenant, due);
            await scope.ServiceProvider.GetRequiredService<RateLimitCounterCleanupJob>().RunAsync(Ct);
        }
        await ReleaseAsync(host, tenantId, [oldBucket.Key], 1);

        Assert.False((await ReserveAsync(host, tenantId, [nextBucket])).Admitted);
        Assert.False((await ReserveAsync(host, activeTenant, [active])).Admitted);
        await InScopeAsync(host, tenantId, async (services, ct) =>
        {
            var db = services.GetRequiredService<ApplicationDbContext>();
            var oldRows = await db.Database.SqlQuery<int>($"""
                SELECT "Count" AS "Value" FROM tenant."WindowQuotaCounters" WHERE "WindowKey" = {oldBucket.Key.WindowKey}
                """).ToListAsync(ct);
            Assert.Empty(oldRows);
            return Result.Success();
        });
    }

    [Fact]
    public async Task Migration_can_go_back_empty_but_refuses_to_remove_active_counts()
    {
        await using var isolated = new ApiFactory { BackgroundJobs = false, ManualDispatch = true };
        await isolated.InitializeAsync();
        var tenantId = await TenantAsync(isolated);
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(isolated.AdminConnectionString);
        options.UseOpenIddict<Guid>();
        await using var db = new ApplicationDbContext(options.Options, new TenantContext());
        var migrations = db.Database.GetMigrations().ToList();
        var index = migrations.FindIndex(id => id.EndsWith("_WindowQuotaCounters", StringComparison.Ordinal));
        Assert.True(index > 0);
        var previous = migrations[index - 1];
        var current = migrations[index];
        var migrator = db.GetService<IMigrator>();

        await migrator.MigrateAsync(previous, Ct);
        Assert.DoesNotContain(current, await db.Database.GetAppliedMigrationsAsync(Ct));
        await migrator.MigrateAsync(current, Ct);
        Assert.True((await ReserveAsync(isolated, tenantId, [Bucket(isolated, 'a', 1)])).Admitted);

        var refused = await Assert.ThrowsAsync<PostgresException>(() => migrator.MigrateAsync(previous, Ct));
        Assert.Equal(PostgresErrorCodes.RaiseException, refused.SqlState);
        Assert.Contains(current, await db.Database.GetAppliedMigrationsAsync(Ct));
    }

    private WebApplicationFactory<Program> Replica(TimeProvider clock) =>
        factory.WithWebHostBuilder(builder => builder
            .UseSetting("ConnectionStrings:cache", "127.0.0.1:1,abortConnect=false,connectTimeout=100,connectRetry=0")
            .ConfigureTestServices(services => services.Replace(ServiceDescriptor.Singleton(clock))));

    private async Task<Guid> TenantAsync(WebApplicationFactory<Program>? host = null)
    {
        await using var scope = (host ?? factory).Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var tenant = Tenant.CreateBusiness("Window quotas", requiresApproval: false);
        Assert.True(tenant.Activate().IsSuccess);
        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            services.GetRequiredService<ApplicationDbContext>().Tenants.Add(tenant);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        return tenant.Id;
    }

    private static WindowQuotaBucket Bucket(WebApplicationFactory<Program> host, char subject, int limit, bool civil = true,
        string timeZoneId = "America/Argentina/Buenos_Aires")
    {
        var resolver = host.Services.GetRequiredService<WindowQuotaWindowResolver>();
        var window = civil ? resolver.CurrentCivilDay(timeZoneId) : resolver.CurrentUtcMinute();
        return new(new(WindowQuotaPurpose.DocumentRead, window.Key, new string(subject, 64)), window.EndUtc, limit);
    }

    private static async Task<WindowQuotaTally> ReserveAsync(WebApplicationFactory<Program> host, Guid tenantId,
        WindowQuotaBucket[] buckets, int amount = 1) =>
        (await InScopeAsync(host, tenantId, async (services, ct) =>
            Result.Success(await services.GetRequiredService<IWindowQuotaCounter>().TryReserveAsync(buckets, amount, ct)))).Value;

    private static Task<Result> ReleaseAsync(WebApplicationFactory<Program> host, Guid tenantId, WindowQuotaKey[] keys, int amount) =>
        InScopeAsync(host, tenantId, async (services, ct) =>
        {
            await services.GetRequiredService<IWindowQuotaCounter>().ReleaseAsync(keys, amount, ct);
            return Result.Success();
        });

    private static async Task<TResult> InScopeAsync<TResult>(WebApplicationFactory<Program> host, Guid tenantId,
        Func<IServiceProvider, CancellationToken, Task<TResult>> work) where TResult : Result
    {
        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        return await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(ct => work(services, ct), CommitPolicy.OnSuccess, Ct);
    }
}

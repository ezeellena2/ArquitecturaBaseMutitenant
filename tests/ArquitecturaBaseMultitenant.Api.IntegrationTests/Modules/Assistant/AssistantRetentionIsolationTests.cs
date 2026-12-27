using System.Data.Common;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Domain.Platform;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant.Retention;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;

public sealed class AssistantRetentionIsolationTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_platform_failure_leaves_only_the_failed_work_and_does_not_skip_the_journal(bool listing)
    {
        await using var factory = new ApiFactory { BackgroundJobs = false };
        await factory.InitializeAsync();
        using var client = AssistantTestData.Client(factory);
        var owner = await AccountJourney.RegisterAsync(factory, client, Ct);
        var first = await OrganizationJourney.StageAsync(factory, owner, "Norte", Ct);
        var second = await OrganizationJourney.StageAsync(factory, owner, "Sur", Ct);
        var expired = factory.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime.AddDays(-45);
        var platform = Enumerable.Range(0, 2).Select(_ => PlatformAssistantConversation.Create(owner.UserId, expired))
            .OrderBy(row => row.Id).ToArray();
        var local = Enumerable.Range(0, listing ? 2 : 97).Select(_ => AssistantConversation.Create(owner.UserId, Access.Business, expired))
            .OrderBy(row => row.Id).ToArray();
        await SeedAsync(factory, null, platform);
        await SeedAsync(factory, first, local);
        await SeedAsync(factory, second, AssistantConversation.Create(owner.UserId, Access.Business, expired));

        var journal = new Journal();
        var writes = new WriteFault(listing ? [] : [platform[0].Id, local[0].Id, local[^2].Id]);
        var reads = new ListingFault { Enabled = listing };
        var log = new FakeLogger<AssistantRetentionJob>();
        using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.AddDbContext<ApplicationDbContext>(options => options.AddInterceptors(writes, reads));
            services.AddSingleton<IFileStoreMaintenance>(journal);
            services.AddSingleton<ILogger<AssistantRetentionJob>>(log);
        }));
        var worker = ActivatorUtilities.CreateInstance<AssistantRetentionJob>(host.Services);
        var result = await worker.RunAsync(Ct);
        Assert.Equal(new ScheduledJobResult(JobRunOutcome.Partial, JobRunReason.ScopesFailed,
            listing ? 1 : 3, Affected: listing ? 3 : 97), result);
        Assert.Equal(1, journal.Reads);
        Assert.Contains(log.Collector.GetSnapshot(), record => record.Level == LogLevel.Warning);
        Assert.Equal(listing ? 0 : 3, writes.Attempts);
        Assert.Equal(listing ? 1 : 0, reads.Attempts);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.Equal(listing ? 2 : 1, await db.Set<PlatformAssistantConversation>().CountAsync(Ct));
            using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(first);
            var remaining = await db.Set<AssistantConversation>().Select(row => row.Id).ToArrayAsync(Ct);
            if (listing) Assert.Empty(remaining);
            else Assert.Equal(new[] { local[0].Id, local[^2].Id }, remaining.Order());
        }
        reads.Enabled = false;
        writes.Blocked.Clear();
        Assert.Equal(listing ? 2 : 3, await worker.RunOnceAsync(Ct));
        Assert.Equal(0, await worker.RunOnceAsync(Ct));
    }

    [Fact]
    public async Task A_failing_platform_snapshot_does_not_starve_the_next_page_or_lose_its_index()
    {
        await using var factory = new ApiFactory { BackgroundJobs = false };
        await factory.InitializeAsync();
        using var client = AssistantTestData.Client(factory);
        var owner = await AccountJourney.RegisterAsync(factory, client, Ct);
        var personal = await AssistantTestData.ActiveTenantAsync(client);
        var expired = factory.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime.AddDays(-2);
        var rows = Enumerable.Range(0, 100).Select(_ => PlatformAssistantDurableOperation.Create(owner.UserId, Guid.CreateVersion7(),
            "platform", "/example", Guid.CreateVersion7(), "assistant.quick", 200, null, "{}", "fixture", expired, [owner.UserId])).ToArray();
        var indices = rows.Select(row => AssistantSnapshotRetentionIndex.Create(row.Id, null, expired)).OrderBy(row => row.Id).ToArray();
        var next = AssistantDurableOperation.Create(owner.UserId, Access.Consumer, Guid.CreateVersion7(),
            "personal", "/example", Guid.CreateVersion7(), "assistant.quick", 200, null, "{}", "fixture", expired.AddHours(1), [owner.UserId]);
        await SeedAsync(factory, null, [.. rows, .. indices]);
        await SeedAsync(factory, personal, next, AssistantSnapshotRetentionIndex.Create(next.Id, personal, next.CreatedAtUtc));
        var damaged = new EmptyingFault(indices[0].OperationId);
        var log = new FakeLogger<AssistantSnapshotRetentionJob>();
        using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.AddDbContext<ApplicationDbContext>(options => options.AddInterceptors(damaged));
            services.AddSingleton<ILogger<AssistantSnapshotRetentionJob>>(log);
        }));
        var worker = ActivatorUtilities.CreateInstance<AssistantSnapshotRetentionJob>(host.Services);
        var result = await worker.RunAsync(Ct);
        Assert.Equal(new ScheduledJobResult(JobRunOutcome.Partial, JobRunReason.ScopesFailed, 1, Affected: 100), result);
        // Primero en su lote, que revierte entero, y después sola.
        Assert.Equal(2, damaged.Attempts);
        Assert.Contains(log.Collector.GetSnapshot(), record => record.Level == LogLevel.Warning);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var pending = await db.Set<AssistantSnapshotRetentionIndex>().SingleAsync(Ct);
            Assert.Equal(indices[0].Id, pending.Id);
            Assert.Equal("{}", (await db.Set<PlatformAssistantDurableOperation>().SingleAsync(row => row.Id == pending.OperationId, Ct)).SnapshotJson);
            using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(personal);
            Assert.Null((await db.Set<AssistantDurableOperation>().SingleAsync(row => row.Id == next.Id, Ct)).SnapshotJson);
        }
        damaged.OperationId = null;
        Assert.Equal(1, await worker.RunOnceAsync(Ct));
        Assert.Equal(0, await worker.RunOnceAsync(Ct));
    }

    private static async Task SeedAsync(ApiFactory factory, Guid? id, params object[] rows)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = id is { } value ? services.GetRequiredService<ITenantScope>().Enter(value) : null;
        var result = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            services.GetRequiredService<ApplicationDbContext>().AddRange(rows);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(result.IsSuccess, result.Error.Code);
    }

    // La pasada limpia varios alcances a la vez.
    private sealed class WriteFault(HashSet<Guid> blocked) : SaveChangesInterceptor
    {
        private int attempts;
        public HashSet<Guid> Blocked => blocked;
        public int Attempts => Volatile.Read(ref attempts);

        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData,
            InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (eventData.Context!.ChangeTracker.Entries().Any(entry => entry.State == EntityState.Deleted
                && entry.Entity is ArquitecturaBaseMultitenant.Domain.Common.Entity row && blocked.Contains(row.Id)))
            {
                Interlocked.Increment(ref attempts);
                throw new InvalidOperationException("Simulated write failure");
            }
            return ValueTask.FromResult(result);
        }
    }

    /// <summary>Falla el vaciado de una copia, sola o dentro de su lote.</summary>
    private sealed class EmptyingFault(Guid operationId) : DbCommandInterceptor
    {
        public Guid? OperationId { get; set; } = operationId;
        public int Attempts { get; private set; }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            if (OperationId is { } id && command.CommandText.Contains("UPDATE platform.\"PlatformAssistantDurableOperations\"", StringComparison.Ordinal)
                && command.Parameters.Cast<DbParameter>().Any(parameter => parameter.Value is Guid[] ids && ids.Contains(id)))
            {
                Attempts++;
                throw new InvalidOperationException("Simulated write failure");
            }
            return ValueTask.FromResult(result);
        }
    }

    private sealed class ListingFault : DbCommandInterceptor
    {
        public bool Enabled { get; set; }
        public int Attempts { get; private set; }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            if (Enabled && command.CommandText.Contains("FROM platform.\"PlatformAssistantConversations\"", StringComparison.Ordinal))
            {
                Attempts++;
                throw new InvalidOperationException("Simulated listing failure");
            }
            return ValueTask.FromResult(result);
        }
    }

    private sealed class Journal : IFileStoreMaintenance
    {
        public int Reads { get; private set; }

        public Task<IReadOnlyList<string>> ListUnconfirmedAsync(string category, DateTime cutoffUtc, CancellationToken ct)
        {
            Assert.Equal("assistant", category);
            Reads++;
            return Task.FromResult<IReadOnlyList<string>>([]);
        }

        public Task<IReadOnlyList<UnconfirmedFile>> ListUnconfirmedFilesAsync(DateTime cutoffUtc, CancellationToken ct) =>
            throw new NotSupportedException();
        public IAsyncEnumerable<IReadOnlyList<UnconfirmedFile>> ReadUnconfirmedFilePagesAsync(DateTime cutoffUtc, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task ConfirmAsync(string storageKey, string category, CancellationToken ct) => throw new NotSupportedException();

        public Task DiscardInterruptedAsync(string category, DateTime cutoffUtc, CancellationToken ct)
        {
            Assert.Equal("assistant", category);
            return Task.CompletedTask;
        }
    }
}

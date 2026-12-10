using System.Runtime.CompilerServices;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Services.Files;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Files;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Files;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Files;

[Collection(ManualJobsGroup.Name)]
public sealed class StoredFileLifecycleTests(ManualJobsFixture fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Release_uses_the_owners_transaction_and_only_deletes_released_files_after_storage_succeeds()
    {
        var store = new TestStore();
        var queue = new TestQueue();
        await using var host = CreateHost(store, queue);
        var owner = NewOrganization("B9 release owner");
        var other = NewOrganization("B9 another owner");
        var ownerFiles = CreateFiles(store, owner.Id, 2);
        var otherFile = Assert.Single(CreateFiles(store, other.Id, 1));
        var ownedIds = await AddAsync(host.Services, owner, ownerFiles);
        var otherId = Assert.Single(await AddAsync(host.Services, other, [otherFile]));
        var releasedAtUtc = host.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        await MarkAsync(host.Services, other.Id, [otherId], releasedAtUtc);

        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(owner.Id);
        var writer = services.GetRequiredService<StoredFileWriter>();
        var work = services.GetRequiredService<IUnitOfWork>();
        var consumer = services.GetRequiredService<IQueuedMessageConsumer<DeleteStoredFiles>>();
        await Assert.ThrowsAsync<InvalidOperationException>(() => writer.ReleaseAsync([ownedIds[0]], Ct));

        var rolledBack = await work.ExecuteInTransactionAsync(async ct =>
        {
            await writer.ReleaseAsync([ownedIds[0]], ct);
            return Result.Failure(Error.Conflict("Test.Rollback", "Rollback."));
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(rolledBack.IsFailure);
        Assert.Null(await ReleasedAtAsync(services, ownedIds[0]));
        queue.Messages.Clear();

        await work.ExecuteInTransactionAsync(async ct =>
        {
            await writer.ReleaseAsync([ownedIds[0], ownedIds[0], otherId], ct);
            await writer.ReleaseAsync([ownedIds[0]], ct);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);

        var sent = Assert.Single(queue.Messages);
        Assert.Equal(owner.Id, sent.TenantId);
        Assert.Equal([ownedIds[0]], sent.FileIds);
        Assert.NotNull(await ReleasedAtAsync(services, ownedIds[0]));

        var message = new DeleteStoredFiles(owner.Id, [ownedIds[0], ownedIds[1], otherId]);
        await Assert.ThrowsAsync<InvalidOperationException>(() => consumer.ConsumeAsync(message with { TenantId = other.Id }, Ct));
        store.FailOnDelete = ownerFiles[0].ThumbnailKey;
        await Assert.ThrowsAsync<IOException>(() => consumer.ConsumeAsync(message, Ct));
        Assert.NotNull(await ReleasedAtAsync(services, ownedIds[0]));
        Assert.DoesNotContain(ownerFiles[0].StorageKey, store.Objects);
        Assert.Contains(ownerFiles[0].ThumbnailKey!, store.Objects);

        store.FailOnDelete = null;
        Assert.True((await consumer.ConsumeAsync(message, Ct)).IsSuccess);
        Assert.True((await consumer.ConsumeAsync(message, Ct)).IsSuccess);
        var repository = services.GetRequiredService<IStoredFileRepository>();
        await work.ExecuteInTransactionAsync(async ct =>
        {
            await repository.DeleteReleasedAsync([ownedIds[1], otherId], ct);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);

        var db = services.GetRequiredService<ApplicationDbContext>();
        Assert.False(await db.Set<StoredFile>().AnyAsync(file => file.Id == ownedIds[0], Ct));
        Assert.True(await db.Set<StoredFile>().AnyAsync(file => file.Id == ownedIds[1], Ct));
        Assert.Contains(ownerFiles[1].StorageKey, store.Objects);
        Assert.Contains(otherFile.StorageKey, store.Objects);
        await using var otherScope = host.Services.CreateAsyncScope();
        using var otherAccess = otherScope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(other.Id);
        Assert.Equal(releasedAtUtc, await ReleasedAtAsync(otherScope.ServiceProvider, otherId));
    }

    [Fact]
    public async Task Safety_net_checks_both_keys_by_owner_and_requeues_due_files_in_bounded_pages()
    {
        var store = new TestStore();
        var queue = new TestQueue();
        await using var host = CreateHost(store, queue);
        var suspended = NewOrganization("B9 suspended owner");
        Assert.True(suspended.Suspend().IsSuccess);
        var active = NewOrganization("B9 no_due_files");
        var suspendedFiles = CreateFiles(store, suspended.Id, StoredFileCleanupPolicy.BatchSize + 1);
        var kept = Assert.Single(CreateFiles(store, active.Id, 1));
        var platformFile = Assert.Single(CreateFiles(store, null, 1));
        var dueIds = await AddAsync(host.Services, suspended, suspendedFiles);
        var recentId = Assert.Single(await AddAsync(host.Services, active, [kept]));
        var platformId = Assert.Single(await AddAsync(host.Services, null, [platformFile]));

        var time = host.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        await MarkAsync(host.Services, suspended.Id, dueIds, time.AddHours(-2));
        await MarkAsync(host.Services, active.Id, [recentId], time.AddMinutes(-30));
        await MarkAsync(host.Services, null, [platformId], time.AddHours(-2));

        var failedOrphan = NewKey(store);
        var otherOrphan = NewKey(store);
        store.FailOnDelete = failedOrphan;
        store.Pages =
        [
            [new(suspendedFiles[0].StorageKey, suspended.Id), new(suspendedFiles[0].ThumbnailKey!, suspended.Id),
                new(failedOrphan, suspended.Id)],
            [new(platformFile.ThumbnailKey!, null), new(kept.StorageKey, active.Id), new(otherOrphan, null)],
        ];
        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var reader = services.GetRequiredService<IStoredFileCleanupReader>();
        Assert.Equal([suspended.Id], await reader.ListOrganizationsWithReleasedFilesAsync(time.AddHours(-1), Ct));
        await services.GetRequiredService<StoredFileSafetyNetJob>().RunAsync(Ct);

        Assert.Equal(time.AddHours(-24), store.CutoffUtc);
        Assert.Equal(2, store.PagesRead);
        Assert.Contains(suspendedFiles[0].StorageKey, store.Confirmed);
        Assert.Contains(suspendedFiles[0].ThumbnailKey!, store.Confirmed);
        Assert.Contains(kept.StorageKey, store.Confirmed);
        Assert.Contains(platformFile.ThumbnailKey!, store.Confirmed);
        Assert.Contains(failedOrphan, store.Objects);
        Assert.DoesNotContain(otherOrphan, store.Objects);

        var organizationBatches = queue.Messages.Where(message => message.TenantId == suspended.Id).ToArray();
        Assert.Equal([StoredFileCleanupPolicy.BatchSize, 1], organizationBatches.Select(message => message.FileIds.Count));
        Assert.Equal(dueIds.Order(), organizationBatches.SelectMany(message => message.FileIds).Order());
        var platformBatch = Assert.Single(queue.Messages, message => message.TenantId is null);
        Assert.Equal([platformId], platformBatch.FileIds);
        Assert.DoesNotContain(queue.Messages, message => message.TenantId == active.Id);

        var consumer = services.GetRequiredService<IQueuedMessageConsumer<DeleteStoredFiles>>();
        Assert.True((await consumer.ConsumeAsync(platformBatch, Ct)).IsSuccess);
        Assert.DoesNotContain(platformFile.StorageKey, store.Objects);
        Assert.DoesNotContain(platformFile.ThumbnailKey!, store.Objects);
        var db = services.GetRequiredService<ApplicationDbContext>();
        Assert.False(await db.Set<PlatformStoredFile>().AnyAsync(file => file.Id == platformId, Ct));
    }

    private WebApplicationFactory<Program> CreateHost(TestStore store, TestQueue queue) =>
        fixture.Factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IFileStore>();
            services.RemoveAll<IFileStoreMaintenance>();
            services.RemoveAll<IMessageQueue>();
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<IFileStore>(store);
            services.AddSingleton<IFileStoreMaintenance>(store);
            services.AddSingleton<IMessageQueue>(queue);
            services.AddSingleton<TimeProvider>(new FakeTimeProvider(new DateTimeOffset(2026, 12, 9, 18, 0, 0, TimeSpan.Zero)));
        }));

    private static Tenant NewOrganization(string name)
    {
        var tenant = Tenant.CreateBusiness(name, requiresApproval: false);
        Assert.True(tenant.Activate().IsSuccess);
        return tenant;
    }

    private static VerifiedFile[] CreateFiles(TestStore store, Guid? tenantId, int count) =>
        [.. Enumerable.Range(0, count).Select(_ => new VerifiedFile("forms:record", NewKey(store), NewKey(store),
            "adjunto.pdf", FileMediaTypes.Pdf, 1, new string('a', 64), null, null, tenantId))];

    private static string NewKey(TestStore store)
    {
        var key = Guid.NewGuid().ToString("N");
        store.Objects.Add(key);
        return key;
    }

    private static async Task<Guid[]> AddAsync(IServiceProvider root, Tenant? tenant, IReadOnlyList<VerifiedFile> files)
    {
        await using var scope = root.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var access = tenant is null ? null : services.GetRequiredService<ITenantScope>().Enter(tenant.Id);
        var writer = services.GetRequiredService<StoredFileWriter>();
        var db = services.GetRequiredService<ApplicationDbContext>();
        var result = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            if (tenant is not null) db.Tenants.Add(tenant);
            return Task.FromResult(Result.Success(files.Select(file => writer.Add(file).Id).ToArray()));
        }, CommitPolicy.OnSuccess, Ct);
        return result.Value;
    }

    private static async Task MarkAsync(IServiceProvider root, Guid? tenantId, Guid[] ids, DateTime releasedAtUtc)
    {
        await using var scope = root.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var access = tenantId is { } id ? services.GetRequiredService<ITenantScope>().Enter(id) : null;
        var repository = services.GetRequiredService<IStoredFileRepository>();
        var result = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async token =>
            Result.Success(await repository.MarkReleasedAsync(ids, releasedAtUtc, token)), CommitPolicy.OnSuccess, Ct);
        Assert.Equal(ids.Order(), result.Value.Order());
    }

    private static Task<DateTime?> ReleasedAtAsync(IServiceProvider services, Guid id) =>
        services.GetRequiredService<ApplicationDbContext>().Set<StoredFile>().AsNoTracking().Where(file => file.Id == id)
            .Select(file => file.ReleasedAtUtc).SingleAsync(Ct);

    private sealed class TestQueue : IMessageQueue
    {
        public List<DeleteStoredFiles> Messages { get; } = [];

        public Task SendAsync<TMessage>(TMessage message, CancellationToken cancellationToken) where TMessage : class, IQueuedMessage
        {
            if (message is DeleteStoredFiles delete) Messages.Add(delete);
            return Task.CompletedTask;
        }

        public Task SendAsync<TMessage>(TMessage message, TimeSpan delay, CancellationToken cancellationToken)
            where TMessage : class, IQueuedMessage => throw new NotSupportedException();
    }

    private sealed class TestStore : IFileStore, IFileStoreMaintenance
    {
        public HashSet<string> Objects { get; } = new(StringComparer.Ordinal);
        public HashSet<string> Confirmed { get; } = new(StringComparer.Ordinal);
        public string? FailOnDelete { get; set; }
        public IReadOnlyList<UnconfirmedFile[]> Pages { get; set; } = [];
        public DateTime CutoffUtc { get; private set; }
        public int PagesRead { get; private set; }

        public Task<StoredObject> PutAsync(FileObject file, Stream content, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<Stream?> OpenReadAsync(string storageKey, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task DeleteAsync(string storageKey, CancellationToken cancellationToken)
        {
            if (storageKey == FailOnDelete) throw new IOException("Test storage failure.");
            Objects.Remove(storageKey);
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<string>> ListUnconfirmedAsync(string category, DateTime cutoffUtc, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<UnconfirmedFile>> ListUnconfirmedFilesAsync(DateTime cutoffUtc, CancellationToken ct) =>
            throw new NotSupportedException();

        public async IAsyncEnumerable<IReadOnlyList<UnconfirmedFile>> ReadUnconfirmedFilePagesAsync(DateTime cutoffUtc,
            [EnumeratorCancellation] CancellationToken ct)
        {
            await Task.Yield();
            CutoffUtc = cutoffUtc;
            foreach (var page in Pages)
            {
                ct.ThrowIfCancellationRequested();
                PagesRead++;
                yield return page;
            }
        }

        public Task ConfirmAsync(string storageKey, string category, CancellationToken ct)
        {
            Assert.Equal(FileJournal.Category, category);
            Confirmed.Add(storageKey);
            return Task.CompletedTask;
        }
    }
}

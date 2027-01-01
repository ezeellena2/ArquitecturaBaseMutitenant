using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Services.Files;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Files;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Files;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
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

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_legacy_file_is_released_after_both_owners_in_either_order(bool primaryFirst)
    {
        const string use = "forms:document";
        var store = new TestStore();
        var queue = new TestQueue();
        await using var host = CreateHost(store, queue);
        var owner = NewOrganization("Organización del archivo");
        var other = NewOrganization("Organización ajena");
        var fileId = Assert.Single(await AddAsync(host.Services, owner, CreateFiles(store, owner.Id, 1)));
        await AddAsync(host.Services, other, []);
        var resourceId = Guid.NewGuid();
        var target = new StoredFileReadTarget(fileId, resourceId);

        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(owner.Id, TenantKind.Business);
        var writer = services.GetRequiredService<StoredFileWriter>();
        var reader = services.GetRequiredService<IStoredFileReader>();
        var work = services.GetRequiredService<IUnitOfWork>();
        Assert.NotNull(await reader.FindActiveAsync("forms:record", fileId, Ct));
        await work.ExecuteInTransactionAsync(async ct =>
        {
            Assert.True(await writer.TryRetainAsync(fileId, use, resourceId, ct));
            Assert.True(await writer.TryRetainAsync(fileId, use, resourceId, ct));
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);

        Assert.NotNull(await reader.FindRetainedAsync(use, target, Ct));
        Assert.Null(await reader.FindRetainedAsync(use, target with { ResourceId = Guid.NewGuid() }, Ct));
        Assert.Null(await reader.FindRetainedAsync("otro:vinculo", target, Ct));
        await using (var foreign = host.Services.CreateAsyncScope())
        {
            var outside = foreign.ServiceProvider;
            using var foreignTenant = outside.GetRequiredService<ITenantScope>().Enter(other.Id, TenantKind.Business);
            Assert.Null(await outside.GetRequiredService<IStoredFileReader>().FindRetainedAsync(use, target, Ct));
            var unauthorized = await outside.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
                Result.Success(await outside.GetRequiredService<StoredFileWriter>().TryRetainAsync(fileId, use, resourceId, ct)), CommitPolicy.OnSuccess, Ct);
            Assert.False(unauthorized.Value);
        }

        Task ReleaseAsync(bool primary) => work.ExecuteInTransactionAsync(async ct =>
        {
            if (primary) await writer.ReleaseAsync([fileId], ct);
            else await writer.ReleaseRetainedAsync(fileId, use, resourceId, ct);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);

        await ReleaseAsync(primaryFirst);
        Assert.Empty(queue.Messages);
        Assert.Null(await ReleasedAtAsync(services, fileId));
        Assert.Equal(primaryFirst, await reader.FindRetainedAsync(use, target, Ct) is not null);
        Assert.Equal(!primaryFirst, await reader.FindActiveAsync("forms:record", fileId, Ct) is not null);

        await ReleaseAsync(!primaryFirst);
        await ReleaseAsync(primaryFirst);
        await ReleaseAsync(!primaryFirst);
        Assert.Equal(fileId, Assert.Single(Assert.Single(queue.Messages).FileIds));
        Assert.NotNull(await ReleasedAtAsync(services, fileId));
        Assert.Null(await reader.FindRetainedAsync(use, target, Ct));
    }

    [Fact]
    public async Task Releasing_while_another_transaction_attaches_rechecks_links_after_the_lock()
    {
        const string use = "forms:document";
        var store = new TestStore();
        var queue = new TestQueue();
        await using var host = CreateHost(store, queue);
        var owner = NewOrganization("Dos referencias de un archivo");
        var fileId = Assert.Single(await AddAsync(host.Services, owner, CreateFiles(store, owner.Id, 1)));
        var resourceId = Guid.NewGuid();
        var retained = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var commitAllowed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        Task InScopeAsync(Func<StoredFileWriter, CancellationToken, Task> apply) => host.Services.GetRequiredService<TenantJobRunner>()
            .RunInResolvedScopeAsync(owner.Id, (services, token) => services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
                {
                    await apply(services.GetRequiredService<StoredFileWriter>(), ct);
                    return Result.Success();
                }, CommitPolicy.OnSuccess, token), Ct);

        var attach = InScopeAsync(async (writer, ct) =>
        {
            Assert.True(await writer.TryRetainAsync(fileId, use, resourceId, ct));
            retained.SetResult();
            await commitAllowed.Task.WaitAsync(ct);
        });
        await await Task.WhenAny(retained.Task, attach).WaitAsync(TimeSpan.FromSeconds(20), Ct);
        var release = InScopeAsync((writer, ct) =>
        {
            releaseStarted.SetResult();
            return writer.ReleaseAsync([fileId], ct);
        });
        try
        {
            await releaseStarted.Task.WaitAsync(TimeSpan.FromSeconds(20), Ct);
        }
        finally
        {
            commitAllowed.TrySetResult();
        }
        await Task.WhenAll(attach, release);

        Assert.Empty(queue.Messages);
        await InScopeAsync((writer, ct) => writer.ReleaseRetainedAsync(fileId, use, resourceId, ct));
        Assert.Equal(fileId, Assert.Single(Assert.Single(queue.Messages).FileIds));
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
        var owners = await reader.FindReleasedFileOwnersAsync(time.AddHours(-1), time, Ct);
        Assert.Equal([suspended.Id], owners.OrganizationIds);
        Assert.True(owners.PlatformDue);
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

    [Fact]
    public async Task Safety_net_backs_off_a_file_already_requeued_and_gives_up_after_the_last_attempt()
    {
        var store = new TestStore();
        var queue = new TestQueue();
        await using var host = CreateHost(store, queue);
        var organization = NewOrganization("KAN-707 backoff");
        var files = CreateFiles(store, organization.Id, 1);
        var fileId = Assert.Single(await AddAsync(host.Services, organization, files));
        var time = (FakeTimeProvider)host.Services.GetRequiredService<TimeProvider>();
        await MarkAsync(host.Services, organization.Id, [fileId], time.GetUtcNow().UtcDateTime.AddHours(-2));

        await RunSafetyNetAsync(host.Services);
        await RunSafetyNetAsync(host.Services);
        Assert.Equal(1, Requeued(queue, organization.Id));

        // La espera se duplica: a la hora vuelve, y la siguiente recién dos horas después.
        time.Advance(TimeSpan.FromHours(1));
        await RunSafetyNetAsync(host.Services);
        time.Advance(TimeSpan.FromHours(1));
        await RunSafetyNetAsync(host.Services);
        Assert.Equal(2, Requeued(queue, organization.Id));

        for (var day = 0; day < StoredFileCleanupPolicy.MaxRescueAttempts + 5; day++)
        {
            time.Advance(StoredFileCleanupPolicy.MaxRescueDelay);
            await RunSafetyNetAsync(host.Services);
        }

        Assert.Equal(StoredFileCleanupPolicy.MaxRescueAttempts, Requeued(queue, organization.Id));
    }

    [Fact]
    public async Task A_file_that_always_fails_does_not_keep_the_rest_of_its_batch()
    {
        var store = new TestStore();
        var queue = new TestQueue();
        await using var host = CreateHost(store, queue);
        var organization = NewOrganization("KAN-707 poisoned batch");
        var files = CreateFiles(store, organization.Id, 3);
        var ids = await AddAsync(host.Services, organization, files);
        var nowUtc = host.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        await MarkAsync(host.Services, organization.Id, ids, nowUtc.AddHours(-2));
        store.FailOnDelete = files[0].StorageKey;

        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var access = services.GetRequiredService<ITenantScope>().Enter(organization.Id);
        var consumer = services.GetRequiredService<IQueuedMessageConsumer<DeleteStoredFiles>>();
        await Assert.ThrowsAsync<IOException>(() => consumer.ConsumeAsync(new(organization.Id, ids), Ct));

        var left = await services.GetRequiredService<ApplicationDbContext>().Set<StoredFile>().AsNoTracking()
            .Where(file => ids.Contains(file.Id)).Select(file => file.StorageKey).ToArrayAsync(Ct);
        Assert.Equal([files[0].StorageKey], left);

        store.FailOnDelete = null;
        Assert.True((await consumer.ConsumeAsync(new(organization.Id, ids), Ct)).IsSuccess);
    }

    [Fact]
    public async Task A_batch_cut_in_the_middle_keeps_what_it_already_deleted_and_the_next_attempt_takes_only_the_rest()
    {
        var store = new TestStore();
        await using var host = CreateHost(store, new TestQueue());
        var organization = NewOrganization("Lote cortado");
        var files = CreateFiles(store, organization.Id, StoredFileCleanupPolicy.BatchSize);
        var active = Assert.Single(CreateFiles(store, organization.Id, 1));
        var ids = await AddAsync(host.Services, organization, files);
        await AddAsync(host.Services, organization, [active], isNew: false);
        await MarkAsync(host.Services, organization.Id, ids, NowUtc(host.Services).AddHours(-2));

        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var access = services.GetRequiredService<ITenantScope>().Enter(organization.Id);
        var consumer = services.GetRequiredService<IQueuedMessageConsumer<DeleteStoredFiles>>();

        // Dos borrados por archivo. Falla el original del tercero y el plazo vence en la miniatura del número 41.
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        var calls = 0;
        store.BeforeDelete = () =>
        {
            calls++;
            if (calls == 5) throw new IOException("Test storage failure.");
            if (calls == 81) stop.Cancel();
        };
        var cut = await Record.ExceptionAsync(() => consumer.ConsumeAsync(new(organization.Id, ids), stop.Token));

        var pending = files.Where(file => store.Objects.Contains(file.StorageKey) || store.Objects.Contains(file.ThumbnailKey!));
        var left = await StoredKeysAsync(services, ids);
        Assert.Equal(StoredFileCleanupPolicy.BatchSize - 39, left.Length);
        Assert.Equal(pending.Select(file => file.StorageKey).Order(StringComparer.Ordinal), left.Order(StringComparer.Ordinal));
        // Sale la primera falla. El ejecutor la trata como vencida porque su token está cancelado.
        Assert.IsType<IOException>(cut);

        calls = 0;
        store.BeforeDelete = () => calls++;
        Assert.True((await consumer.ConsumeAsync(new(organization.Id, ids), Ct)).IsSuccess);
        Assert.Equal(left.Length * 2, calls);
        Assert.Empty(await StoredKeysAsync(services, ids));
        Assert.Equal(new[] { active.StorageKey, active.ThumbnailKey! }.Order(), store.Objects.Order());
    }

    [Fact]
    public async Task A_crash_before_confirming_a_batch_leaves_its_rows_and_the_next_delivery_finishes_it()
    {
        var store = new TestStore();
        await using var host = CreateHost(store, new TestQueue());
        await using var crashing = CreateHost(store, new TestQueue(),
            configure: services => FailingCommitUnitOfWork.Replace(services, new CommitFailureProbe()));
        var organization = NewOrganization("Caída antes de confirmar");
        var files = CreateFiles(store, organization.Id, StoredFileCleanupPolicy.BatchSize);
        var active = Assert.Single(CreateFiles(store, organization.Id, 1));
        var ids = await AddAsync(host.Services, organization, files);
        var activeId = Assert.Single(await AddAsync(host.Services, organization, [active], isNew: false));
        await MarkAsync(host.Services, organization.Id, ids, NowUtc(host.Services).AddHours(-2));

        await Assert.ThrowsAsync<ExpectedCommitFailure>(() => DeliverAsync(crashing.Services));
        Assert.Equal(new[] { active.StorageKey, active.ThumbnailKey! }.Order(), store.Objects.Order());
        Assert.Equal(ids.Length, await CountAsync(ids));

        await DeliverAsync(host.Services);
        Assert.Equal(0, await CountAsync(ids));
        Assert.Equal(1, await CountAsync([activeId]));

        async Task DeliverAsync(IServiceProvider root)
        {
            await using var scope = root.CreateAsyncScope();
            using var access = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(organization.Id);
            var consumer = scope.ServiceProvider.GetRequiredService<IQueuedMessageConsumer<DeleteStoredFiles>>();
            Assert.True((await consumer.ConsumeAsync(new(organization.Id, ids), Ct)).IsSuccess);
        }

        async Task<int> CountAsync(Guid[] wanted)
        {
            await using var scope = host.Services.CreateAsyncScope();
            using var access = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(organization.Id);
            return (await StoredKeysAsync(scope.ServiceProvider, wanted)).Length;
        }
    }

    [Fact]
    public async Task The_rescue_opens_a_unit_of_work_only_for_the_owners_with_something_due()
    {
        // Base propia: lo que otras pruebas dejan liberado también vence.
        await using var isolated = new ApiFactory { BackgroundJobs = false, ManualDispatch = true };
        await isolated.InitializeAsync();
        var store = new TestStore();
        var queue = new TestQueue();
        var opened = new ConcurrentQueue<Guid?>();
        await using var host = CreateHost(store, queue, isolated, services => ObservedUnitOfWork.Replace(services, opened));
        var organization = NewOrganization("Con pendientes");
        var quiet = NewOrganization("Sin pendientes");
        var ids = await AddAsync(host.Services, organization, CreateFiles(store, organization.Id, 2));
        await AddAsync(host.Services, quiet, CreateFiles(store, quiet.Id, 1));
        var platformIds = await AddAsync(host.Services, null, CreateFiles(store, null, 2));
        var time = (FakeTimeProvider)host.Services.GetRequiredService<TimeProvider>();

        // Nada liberado, o liberado hace menos de una hora: no hay candidatos.
        Assert.Empty(await OwnersAsync());
        await MarkAsync(host.Services, organization.Id, [ids[0]], NowUtc(host.Services).AddMinutes(-30));
        await MarkAsync(host.Services, null, [platformIds[0]], NowUtc(host.Services).AddMinutes(-30));
        Assert.Empty(await OwnersAsync());
        Assert.Empty(queue.Messages);

        time.Advance(TimeSpan.FromHours(1));
        Assert.Equal([null, organization.Id], await OwnersAsync());
        Assert.Equal([null, organization.Id], queue.Messages.Select(message => message.TenantId));

        // Lo recién encolado espera. Solo uno de los dos dueños vuelve a tener algo vencido.
        Assert.Empty(await OwnersAsync());
        await MarkAsync(host.Services, organization.Id, [ids[1]], NowUtc(host.Services).AddHours(-2));
        Assert.Equal([organization.Id], await OwnersAsync());
        await MarkAsync(host.Services, null, [platformIds[1]], NowUtc(host.Services).AddHours(-2));
        Assert.Equal([null], await OwnersAsync());

        async Task<Guid?[]> OwnersAsync()
        {
            opened.Clear();
            await RunSafetyNetAsync(host.Services);
            return [.. opened.Distinct()];
        }
    }

    [Fact]
    public async Task Reconciliation_clears_uploads_cut_halfway_after_a_day_and_keeps_recent_linked_and_foreign_ones()
    {
        var root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var store = new LocalFileStore(Options.Create(new LocalFileStoreOptions { RootPath = root }));
        try
        {
            await using var host = CreateHost(store, new TestQueue());
            var organization = NewOrganization("Subidas cortadas");
            var other = NewOrganization("Otra organización");
            await AddAsync(host.Services, other, []);
            var nowUtc = NowUtc(host.Services);
            var overdueUtc = nowUtc.AddHours(-25);

            // Una caída antes de anotar y otra con el contenido a medio escribir, en dos organizaciones y en Plataforma.
            foreach (var ownerId in new Guid?[] { organization.Id, other.Id, null })
            {
                await InterruptedUpload.BeforeTheJournalAsync(store, root, FileJournal.Category, ownerId, overdueUtc, Ct);
                await InterruptedUpload.WhileWritingAsync(store, root, FileJournal.Category, ownerId, overdueUtc, Ct);
            }

            var recent = await InterruptedUpload.BeforeTheJournalAsync(store, root, FileJournal.Category, organization.Id, nowUtc.AddHours(-23), Ct);
            await InterruptedUpload.BeforeTheJournalAsync(store, root, "upload-block", organization.Id, overdueUtc, Ct);
            await InterruptedUpload.WhileWritingAsync(store, root, "upload-block", other.Id, overdueUtc, Ct);
            var active = await InterruptedUpload.BeforeTheJournalAsync(store, root, "upload-block", other.Id, nowUtc.AddHours(-1), Ct);
            var foreign = await InterruptedUpload.BeforeTheJournalAsync(store, root, "assistant", null, overdueUtc, Ct);
            using var content = new MemoryStream([1, 2, 3]);
            var saved = await store.PutAsync(new FileObject(Guid.NewGuid(), FileMediaTypes.Pdf, 3, FileJournal.Category, organization.Id), content, Ct);
            await AddAsync(host.Services, organization, [new VerifiedFile("forms:record", saved.StorageKey, null, "adjunto.pdf",
                FileMediaTypes.Pdf, 3, new string('a', 64), null, null, organization.Id)]);
            var linked = Path.Combine(root, saved.StorageKey);
            File.SetLastWriteTimeUtc(Assert.Single(Directory.GetFiles(root, saved.StorageKey + ".*"), path => path != linked), overdueUtc);

            await RunSafetyNetAsync(host.Services);

            Assert.Equal(new[] { active, foreign, linked, recent }.Order(StringComparer.Ordinal), Directory.GetFiles(root).Order(StringComparer.Ordinal));
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    private static DateTime NowUtc(IServiceProvider services) => services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;

    private static Task<string[]> StoredKeysAsync(IServiceProvider services, Guid[] ids) =>
        services.GetRequiredService<ApplicationDbContext>().Set<StoredFile>().AsNoTracking()
            .Where(file => ids.Contains(file.Id)).Select(file => file.StorageKey).ToArrayAsync(Ct);

    private static async Task RunSafetyNetAsync(IServiceProvider root)
    {
        await using var scope = root.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<StoredFileSafetyNetJob>().RunAsync(Ct);
    }

    private static int Requeued(TestQueue queue, Guid tenantId) => queue.Messages.Count(message => message.TenantId == tenantId);

    private WebApplicationFactory<Program> CreateHost<TStore>(TStore store, TestQueue queue, ApiFactory? factory = null,
        Action<IServiceCollection>? configure = null) where TStore : class, IFileStore, IFileStoreMaintenance =>
        (factory ?? fixture.Factory).WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IFileStore>();
            services.RemoveAll<IFileStoreMaintenance>();
            services.RemoveAll<IMessageQueue>();
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<IFileStore>(store);
            services.AddSingleton<IFileStoreMaintenance>(store);
            services.AddSingleton<IMessageQueue>(queue);
            services.AddSingleton<TimeProvider>(new FakeTimeProvider(new DateTimeOffset(2026, 12, 9, 18, 0, 0, TimeSpan.Zero)));
            configure?.Invoke(services);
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

    private static async Task<Guid[]> AddAsync(IServiceProvider root, Tenant? tenant, IReadOnlyList<VerifiedFile> files, bool isNew = true)
    {
        await using var scope = root.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var access = tenant is null ? null : services.GetRequiredService<ITenantScope>().Enter(tenant.Id);
        var writer = services.GetRequiredService<StoredFileWriter>();
        var db = services.GetRequiredService<ApplicationDbContext>();
        var result = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            if (tenant is not null && isNew) db.Tenants.Add(tenant);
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

    [Fact]
    public async Task A_previous_binary_releases_the_primary_use_without_deleting_a_retained_copy()
    {
        var store = new TestStore();
        var queue = new TestQueue();
        await using var host = CreateHost(store, queue);
        var organization = NewOrganization("Retained file with previous binary");
        var staged = Assert.Single(CreateFiles(store, organization.Id, 1));
        var fileId = Assert.Single(await AddAsync(host.Services, organization, [staged]));
        var resourceId = Guid.NewGuid();
        const string use = "forms:document";
        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var access = services.GetRequiredService<ITenantScope>().Enter(organization.Id, TenantKind.Business);
        var writer = services.GetRequiredService<StoredFileWriter>();
        var work = services.GetRequiredService<IUnitOfWork>();
        var db = services.GetRequiredService<ApplicationDbContext>();
        var clock = services.GetRequiredService<TimeProvider>();
        Assert.True((await work.ExecuteInTransactionAsync(async ct =>
            Result.Success(await writer.TryRetainAsync(fileId, use, resourceId, ct)), CommitPolicy.OnSuccess, Ct)).Value);

        // La consulta del binario anterior sólo conoce la marca de liberación completa.
        var legacy = await work.ExecuteInTransactionAsync(async ct => Result.Success(await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE tenant."StoredFiles" SET "ReleasedAtUtc" = {clock.GetUtcNow().UtcDateTime}
            WHERE "TenantId" = {organization.Id} AND "Id" = {fileId} AND "ReleasedAtUtc" IS NULL
            """, ct)), CommitPolicy.OnSuccess, Ct);
        Assert.Equal(1, legacy.Value);
        Assert.Null(await ReleasedAtAsync(services, fileId));
        var consumer = services.GetRequiredService<IQueuedMessageConsumer<DeleteStoredFiles>>();
        Assert.True((await consumer.ConsumeAsync(new(organization.Id, [fileId]), Ct)).IsSuccess);
        Assert.Contains(staged.StorageKey, store.Objects);
        var reader = services.GetRequiredService<IStoredFileReader>();
        Assert.Null(await reader.FindActiveAsync(staged.Use, fileId, Ct));
        Assert.NotNull(await reader.FindRetainedAsync(use, new(fileId, resourceId), Ct));

        var processed = 0;
        await host.Services.GetRequiredService<TenantJobRunner>().RunResolvedBusinessesAsync([Guid.NewGuid(), organization.Id], async (job, ct) =>
        {
            processed++;
            await job.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async token =>
            {
                await job.GetRequiredService<StoredFileWriter>().ReleaseRetainedAsync(fileId, use, resourceId, token);
                return Result.Success();
            }, CommitPolicy.OnSuccess, ct);
        }, Ct);
        Assert.Equal(1, processed);
        Assert.NotNull(await ReleasedAtAsync(services, fileId));
        Assert.Equal([fileId], Assert.Single(queue.Messages).FileIds);
    }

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
        public Action? BeforeDelete { get; set; }
        public IReadOnlyList<UnconfirmedFile[]> Pages { get; set; } = [];
        public DateTime CutoffUtc { get; private set; }
        public int PagesRead { get; private set; }

        public Task<StoredObject> PutAsync(FileObject file, Stream content, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<Stream?> OpenReadAsync(string storageKey, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task DeleteAsync(string storageKey, CancellationToken cancellationToken)
        {
            BeforeDelete?.Invoke();
            cancellationToken.ThrowIfCancellationRequested();
            if (storageKey == FailOnDelete) throw new IOException("Test storage failure.");
            Objects.Remove(storageKey);
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<string>> ListUnconfirmedAsync(string category, DateTime cutoffUtc, CancellationToken ct) =>
            category == "upload-block" ? Task.FromResult<IReadOnlyList<string>>([]) :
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

        public Task DiscardInterruptedAsync(string category, DateTime cutoffUtc, CancellationToken ct)
        {
            Assert.Contains(category, new[] { FileJournal.Category, "upload-block" });
            return Task.CompletedTask;
        }
    }

    /// <summary>Anota quién abre cada unidad de trabajo: la organización activa, o nadie en Plataforma.</summary>
    private sealed class ObservedUnitOfWork(IUnitOfWork inner, ITenantContext tenant, ConcurrentQueue<Guid?> opened) : IUnitOfWork
    {
        public static void Replace(IServiceCollection services, ConcurrentQueue<Guid?> opened) =>
            services.Replace(ServiceDescriptor.Scoped<IUnitOfWork>(provider => new ObservedUnitOfWork(
                ActivatorUtilities.CreateInstance<UnitOfWork>(provider), provider.GetRequiredService<ITenantContext>(), opened)));

        public Task<TResult> ExecuteInTransactionAsync<TResult>(Func<CancellationToken, Task<TResult>> work, CommitPolicy policy,
            CancellationToken cancellationToken) where TResult : Result
        {
            opened.Enqueue(tenant.TenantId);
            return inner.ExecuteInTransactionAsync(work, policy, cancellationToken);
        }
    }
}

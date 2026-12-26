using System.Collections.Concurrent;
using System.Net;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Files;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant.Retention;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;

/// <summary>
/// La retención del Asistente, corrida a mano en una base y una carpeta sin trabajos de fondo: con la <see cref="ApiFactory"/>
/// compartida, su <see cref="AssistantRetentionJob"/> de fondo purgaría con el reloj real las conversaciones y los
/// archivos que la prueba deja vencidos antes de que los mida (KAN-275).
/// </summary>
[Collection(ManualJobsGroup.Name)]
public sealed class AssistantRetentionTests(ManualJobsFixture fixture)
{
    private readonly ApiFactory factory = fixture.Factory;
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Retention_rechecks_save_and_activity_under_lock_and_stages_files_atomically_without_gates()
    {
        using var client = AssistantTestData.Client(factory);
        var account = await AccountJourney.RegisterAsync(factory, client, Ct);
        var tenant = await AssistantTestData.ActiveTenantAsync(client);
        var expired = await AssistantTestData.ConversationAsync(factory, tenant, account.UserId, Access.Consumer);
        var saved = await AssistantTestData.ConversationAsync(factory, tenant, account.UserId, Access.Consumer);
        var active = await AssistantTestData.ConversationAsync(factory, tenant, account.UserId, Access.Consumer);
        var file = await AssistantReleasedFiles.StoreAsync(factory.Services);
        var cutoff = factory.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime.AddDays(-30);
        using var scope = factory.Services.CreateScope();
        var services = scope.ServiceProvider;
        using var scopeTenant = services.GetRequiredService<ITenantScope>().Enter(tenant);
        var db = services.GetRequiredService<ApplicationDbContext>();
        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            foreach (var id in new[] { expired.Id, saved.Id })
            {
                var row = await db.Set<AssistantConversation>().SingleAsync(row => row.Id == id, ct);
                row.Activity.Touch(cutoff);
                db.Entry(row).Property(row => row.CreatedAtUtc).CurrentValue = cutoff.AddDays(-1);
            }
            db.Add(AssistantAttachment.Create(expired.Id, "private-file.pdf", "application/pdf", file, 3, cutoff));
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        db.ChangeTracker.Clear();
        var candidates = await services.GetRequiredService<IAssistantRetentionRepository>().ListExpiredAsync(cutoff, null, Ct);
        Assert.Contains(candidates, row => row.Id == expired.Id);
        Assert.Contains(candidates, row => row.Id == saved.Id);
        Assert.DoesNotContain(candidates, row => row.Id == active.Id);
        // A save occurring after candidate enumeration must win the same conversation lock.
        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            var row = await db.Set<AssistantConversation>().SingleAsync(row => row.Id == saved.Id, ct);
            row.Update(null, true, factory.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        db.ChangeTracker.Clear();
        var service = services.GetRequiredService<IAssistantRetentionService>();
        Assert.Equal(0, (await service.PurgeAsync(candidates.Single(row => row.Id == saved.Id), cutoff, Ct)).Value);
        Assert.Equal(1, (await service.PurgeAsync(candidates.Single(row => row.Id == expired.Id), cutoff, Ct)).Value);
        Assert.Equal(0, (await service.PurgeAsync(candidates.Single(row => row.Id == expired.Id), cutoff, Ct)).Value);
        Assert.False(await db.Set<AssistantConversation>().AnyAsync(row => row.Id == expired.Id, Ct));
        Assert.True(await db.Set<AssistantConversation>().AnyAsync(row => row.Id == saved.Id, Ct));
        Assert.True(await db.Set<AssistantConversation>().AnyAsync(row => row.Id == active.Id, Ct));
        // Lo soltó en la misma transacción. La limpieza del día lo pide cuando terminó con la organización.
        Assert.Equal(file, await db.Set<AssistantFileCleanup>().Where(row => row.OwnerUserId == account.UserId).Select(row => row.StorageKey).SingleAsync(Ct));
        Assert.True(AssistantReleasedFiles.IsStored(factory.Services, file));
        Assert.True((await service.RequestReleasedFilesAsync(Ct)).IsSuccess);
        await AssistantReleasedFiles.AssertGoneAsync(factory.Services, file);
    }

    /// <summary>
    /// La pantalla promete «se borran solas a los N días sin actividad» y la limpieza pasa una vez por día: a la hora en que vence, una
    /// conversación sin guardar ya no aparece en la lista de su dueño. Por su enlace se sigue abriendo mientras no se borró.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task An_expired_conversation_leaves_the_list_of_its_owner_before_the_daily_run(bool platform)
    {
        using var client = AssistantTestData.Client(factory);
        var account = await AccountJourney.RegisterAsync(factory, client, Ct);
        var tenantId = await AssistantTestData.ActiveTenantAsync(client);
        var access = platform ? Access.Platform : Access.Consumer;
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = platform ? null : services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var days = await services.GetRequiredService<IAssistantRetentionRepository>().RetentionDaysAsync(Ct);
        var limitUtc = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime.AddDays(-days);
        AssistantConversationBase expired = Silent(limitUtc), recent = Silent(limitUtc.AddHours(1)), saved = Silent(limitUtc.AddDays(-90));
        saved.Update(null, true, limitUtc);
        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            services.GetRequiredService<ApplicationDbContext>().AddRange(expired, recent, saved);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);

        var reader = services.GetRequiredService<IAssistantConversationReader>();
        Assert.Equal([recent.Id, saved.Id], await ListAsync(null));
        Assert.Equal([recent.Id], await ListAsync(false));
        Assert.Equal([saved.Id], await ListAsync(true));
        foreach (var row in new[] { expired, recent, saved })
            Assert.NotNull(await reader.FindByIdAsync(account.UserId, access, row.Id, Ct));

        AssistantConversationBase Silent(DateTime sinceUtc) => platform
            ? PlatformAssistantConversation.Create(account.UserId, sinceUtc)
            : AssistantConversation.Create(account.UserId, Access.Consumer, sinceUtc);

        async Task<List<Guid>> ListAsync(bool? onlySaved) =>
            [.. (await reader.ListAsync(account.UserId, access, new AssistantConversationListRequest(null, 10, onlySaved), Ct)).Items.Select(row => row.Id)];
    }

    [Fact]
    public async Task Retention_of_an_organization_conversation_removes_its_proposal_and_keeps_a_saved_one()
    {
        using var client = AssistantTestData.Client(factory);
        var account = await AccountJourney.RegisterAsync(factory, client, Ct);
        var tenant = await OrganizationJourney.StageAsync(factory, account, "Retención de propuestas", Ct);
        var expired = await AssistantTestData.ConversationAsync(factory, tenant, account.UserId, Access.Business);
        var saved = await AssistantTestData.ConversationAsync(factory, tenant, account.UserId, Access.Business);
        var values = new AssistantProposalValues(null, [AssistantTestData.Written("name", "Ventas")]);
        var removed = await AssistantTestData.ProposalAsync(factory, tenant, expired.Id, account.UserId, "roles.create", 1, values);
        var kept = await AssistantTestData.ProposalAsync(factory, tenant, saved.Id, account.UserId, "roles.create", 1, values);
        var cutoff = factory.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime.AddDays(-30);
        using var scope = factory.Services.CreateScope();
        var services = scope.ServiceProvider;
        using var scopeTenant = services.GetRequiredService<ITenantScope>().Enter(tenant);
        var db = services.GetRequiredService<ApplicationDbContext>();
        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            foreach (var id in new[] { expired.Id, saved.Id })
            {
                var row = await db.Set<AssistantConversation>().SingleAsync(row => row.Id == id, ct);
                row.Activity.Touch(cutoff);
                db.Entry(row).Property(row => row.CreatedAtUtc).CurrentValue = cutoff.AddDays(-1);
                if (id == saved.Id) row.Update(null, true, cutoff);
            }
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        db.ChangeTracker.Clear();
        var candidates = await services.GetRequiredService<IAssistantRetentionRepository>().ListExpiredAsync(cutoff, null, Ct);
        var service = services.GetRequiredService<IAssistantRetentionService>();
        foreach (var candidate in candidates.Where(row => row.Id == expired.Id || row.Id == saved.Id))
            Assert.True((await service.PurgeAsync(candidate, cutoff, Ct)).IsSuccess);
        db.ChangeTracker.Clear();
        Assert.False(await db.Set<AssistantConversation>().AnyAsync(row => row.Id == expired.Id, Ct));
        Assert.False(await db.Set<AssistantProposal>().AnyAsync(row => row.Id == removed.Id, Ct));
        Assert.True(await db.Set<AssistantProposal>().AnyAsync(row => row.Id == kept.Id, Ct));
    }

    [Fact]
    public async Task Account_deletion_removes_the_proposals_of_its_organization_conversations()
    {
        using var client = AssistantTestData.Client(factory);
        var account = await AccountJourney.RegisterAsync(factory, client, Ct);
        using var ownerClient = AssistantTestData.Client(factory);
        var owner = await AccountJourney.RegisterAsync(factory, ownerClient, Ct);
        var tenant = await OrganizationJourney.StageAsync(factory, owner, "Baja con propuestas", Ct);
        await OrganizationJourney.AddActiveMemberAsync(factory, tenant, account.UserId, Ct);
        var values = new AssistantProposalValues(null, [AssistantTestData.Written("name", "Ventas")]);
        var leaving = await AssistantTestData.ConversationAsync(factory, tenant, account.UserId, Access.Business);
        var staying = await AssistantTestData.ConversationAsync(factory, tenant, owner.UserId, Access.Business);
        var removed = await AssistantTestData.ProposalAsync(factory, tenant, leaving.Id, account.UserId, "roles.create", 1, values);
        var kept = await AssistantTestData.ProposalAsync(factory, tenant, staying.Id, owner.UserId, "roles.create", 1, values);
        using (var requested = await AccountJourney.PostAsync(client, "/api/me/deletion", new { reason = "Baja con propuestas del Asistente" }, Ct))
            Assert.Equal(HttpStatusCode.OK, requested.StatusCode);
        using (var setup = factory.Services.CreateScope())
        {
            var services = setup.ServiceProvider;
            await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            {
                var db = services.GetRequiredService<ApplicationDbContext>();
                var user = await db.Users.SingleAsync(row => row.Id == account.UserId, ct);
                db.Entry(user).Property(row => row.DeletionScheduledForUtc).CurrentValue =
                    services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime.AddDays(-1);
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
        }
        await DueDeletions.RunAsync(factory.Services, Ct);
        await DueDeletions.RunAsync(factory.Services, Ct);
        using var read = factory.Services.CreateScope();
        var provider = read.ServiceProvider;
        var database = provider.GetRequiredService<ApplicationDbContext>();
        Assert.Equal(UserStatus.Deleted, (await database.Users.AsNoTracking().SingleAsync(row => row.Id == account.UserId, Ct)).Status);
        using (provider.GetRequiredService<ITenantScope>().Enter(tenant))
        {
            Assert.False(await database.Set<AssistantConversation>().AnyAsync(row => row.Id == leaving.Id, Ct));
            Assert.False(await database.Set<AssistantProposal>().AnyAsync(row => row.Id == removed.Id, Ct));
            Assert.True(await database.Set<AssistantProposal>().AnyAsync(row => row.Id == kept.Id, Ct));
        }
    }

    [Fact]
    public async Task Unconfirmed_file_cleanup_searches_every_organization_at_once_confirms_referenced_and_deletes_orphans()
    {
        using var client = AssistantTestData.Client(factory);
        var owner = await AccountJourney.RegisterAsync(factory, client, Ct);
        await OrganizationJourney.StageAsync(factory, owner, "Huérfanos 1", Ct);
        var organization = await OrganizationJourney.StageAsync(factory, owner, "Huérfanos 2", Ct);
        var conversation = await AssistantTestData.ConversationAsync(factory, organization, owner.UserId, Access.Business);
        var platformConversation = PlatformAssistantConversation.Create(owner.UserId, factory.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime);

        var files = factory.Services.GetRequiredService<IFileStore>();
        var maintenance = factory.Services.GetRequiredService<IFileStoreMaintenance>();
        var root = factory.Services.GetRequiredService<IOptions<LocalFileStoreOptions>>().Value.RootPath;
        var now = factory.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var keys = new List<string>();

        try
        {
            for (var index = 0; index < 5; index++)
            {
                await using var stream = new MemoryStream([1, 2, (byte)index]);
                var stored = await files.PutAsync(new FileObject(Guid.NewGuid(), "image/png", 3, "assistant"), stream, Ct);
                keys.Add(stored.StorageKey);
            }

            string[] referencedKeys = [keys[1], keys[2]];
            using (var scope = factory.Services.CreateScope())
            {
                using var tenantScope = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(organization);
                await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
                {
                    scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().AddRange(
                        AssistantAttachment.Create(conversation.Id, "referenciado.png", "image/png", referencedKeys[0], 3, now), platformConversation,
                        PlatformAssistantAttachment.Create(platformConversation.Id, "referenciado.png", "image/png", referencedKeys[1], 3, now));
                    return Task.FromResult(Result.Success());
                }, CommitPolicy.OnSuccess, Ct);
            }

            foreach (var key in keys)
                File.SetLastWriteTimeUtc(Path.Combine(root, key + ".assistant.unconfirmed"), now.AddHours(-25));

            var checkedScopes = new ConcurrentQueue<Guid?>();
            var countingScopes = new CountingScopeFactory(
                factory.Services.GetRequiredService<IServiceScopeFactory>(), checkedScopes, new RetentionFaults());
            var runner = new TenantJobRunner(
                countingScopes, factory.Services.GetRequiredService<ILogger<TenantJobRunner>>());
            var worker = new AssistantRetentionJob(
                countingScopes,
                runner,
                factory.Services.GetRequiredService<TimeProvider>(),
                factory.Services.GetRequiredService<IOptions<AssistantOptions>>(),
                factory.Services.GetRequiredService<ILogger<AssistantRetentionJob>>());

            await worker.RunAsync(Ct);

            Assert.Null(Assert.Single(checkedScopes));

            foreach (var referencedKey in referencedKeys)
            {
                await using var preserved = await files.OpenReadAsync(referencedKey, Ct);
                Assert.NotNull(preserved);
            }

            foreach (var orphanKey in keys.Except(referencedKeys))
                Assert.Null(await files.OpenReadAsync(orphanKey, Ct));

            var remainingUnconfirmed = await maintenance.ListUnconfirmedAsync("assistant", now.AddHours(-24), Ct);
            foreach (var key in keys)
                Assert.DoesNotContain(key, remainingUnconfirmed);
        }
        finally
        {
            foreach (var key in keys)
                await files.DeleteAsync(key, Ct);
        }
    }

    /// <summary>
    /// ADR 0064 §5 y KAN-79: un adjunto que quedó sin mensaje más de un día (un envío cortado) lo borra la retención, con su archivo,
    /// aunque su conversación esté guardada; uno más nuevo sigue, porque todavía lo puede atar un envío.
    /// </summary>
    [Fact]
    public async Task Retention_removes_pending_attachments_older_than_a_day_with_their_files_and_keeps_newer_ones()
    {
        using var client = AssistantTestData.Client(factory);
        var account = await AccountJourney.RegisterAsync(factory, client, Ct);
        var tenant = await AssistantTestData.ActiveTenantAsync(client);
        var conversation = await AssistantTestData.ConversationAsync(factory, tenant, account.UserId, Access.Consumer);
        var files = factory.Services.GetRequiredService<IFileStore>();
        var maintenance = factory.Services.GetRequiredService<IFileStoreMaintenance>();
        var now = factory.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var keys = new List<string>();
        try
        {
            for (var index = 0; index < 2; index++)
            {
                await using var stream = new MemoryStream([4, 5, (byte)index]);
                var stored = await files.PutAsync(new FileObject(Guid.NewGuid(), "image/png", 3, "assistant"), stream, Ct);
                await maintenance.ConfirmAsync(stored.StorageKey, "assistant", Ct);
                keys.Add(stored.StorageKey);
            }
            var stale = AssistantAttachment.Create(conversation.Id, "cortado.png", "image/png", keys[0], 3,
                now - AssistantTechnicalLimits.UnboundAttachmentLifetime - TimeSpan.FromMinutes(1));
            var recent = AssistantAttachment.Create(conversation.Id, "reciente.png", "image/png", keys[1], 3,
                now - AssistantTechnicalLimits.UnboundAttachmentLifetime + TimeSpan.FromMinutes(5));
            using (var scope = factory.Services.CreateScope())
            {
                using var tenantScope = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenant);
                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
                {
                    var saved = await db.Set<AssistantConversation>().SingleAsync(row => row.Id == conversation.Id, ct);
                    saved.Update(null, true, now);
                    db.AddRange(stale, recent);
                    return Result.Success();
                }, CommitPolicy.OnSuccess, Ct);
            }

            await ActivatorUtilities.CreateInstance<AssistantRetentionJob>(factory.Services).RunAsync(Ct);

            using (var scope = factory.Services.CreateScope())
            {
                using var tenantScope = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenant);
                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                Assert.False(await db.Set<AssistantAttachment>().AnyAsync(row => row.Id == stale.Id, Ct));
                Assert.True(await db.Set<AssistantAttachment>().AnyAsync(row => row.Id == recent.Id, Ct));
                Assert.True(await db.Set<AssistantConversation>().AnyAsync(row => row.Id == conversation.Id, Ct));
            }
            await AssistantReleasedFiles.AssertGoneAsync(factory.Services, keys[0]);
            await using (var kept = await files.OpenReadAsync(keys[1], Ct))
                Assert.NotNull(kept);
        }
        finally
        {
            foreach (var key in keys)
                await files.DeleteAsync(key, Ct);
        }
    }

    /// <summary>
    /// Un adjunto pendiente que no se puede purgar queda para la pasada siguiente y no frena a los demás ni la limpieza de archivos
    /// de su organización en la misma pasada.
    /// </summary>
    [Fact]
    public async Task Retention_leaves_a_pending_attachment_that_fails_for_the_next_pass_and_still_purges_the_others_with_their_files()
    {
        using var client = AssistantTestData.Client(factory);
        var account = await AccountJourney.RegisterAsync(factory, client, Ct);
        var tenant = await AssistantTestData.ActiveTenantAsync(client);
        var conversation = await AssistantTestData.ConversationAsync(factory, tenant, account.UserId, Access.Consumer);
        var files = factory.Services.GetRequiredService<IFileStore>();
        var maintenance = factory.Services.GetRequiredService<IFileStoreMaintenance>();
        var clock = factory.Services.GetRequiredService<TimeProvider>();
        var now = clock.GetUtcNow().UtcDateTime;
        var keys = new List<string>();
        try
        {
            for (var index = 0; index < 2; index++)
            {
                await using var stream = new MemoryStream([6, 7, (byte)index]);
                var stored = await files.PutAsync(new FileObject(Guid.NewGuid(), "image/png", 3, "assistant"), stream, Ct);
                await maintenance.ConfirmAsync(stored.StorageKey, "assistant", Ct);
                keys.Add(stored.StorageKey);
            }
            var staleUtc = now - AssistantTechnicalLimits.UnboundAttachmentLifetime - TimeSpan.FromMinutes(1);
            var failing = AssistantAttachment.Create(conversation.Id, "falla.png", "image/png", keys[0], 3, staleUtc);
            var purged = AssistantAttachment.Create(conversation.Id, "cortado.png", "image/png", keys[1], 3, staleUtc);
            using (var scope = factory.Services.CreateScope())
            {
                using var tenantScope = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenant);
                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
                {
                    var saved = await db.Set<AssistantConversation>().SingleAsync(row => row.Id == conversation.Id, ct);
                    saved.Update(null, true, now);
                    db.AddRange(failing, purged);
                    return Result.Success();
                }, CommitPolicy.OnSuccess, Ct);
            }
            var scopes = new CountingScopeFactory(factory.Services.GetRequiredService<IServiceScopeFactory>(), new ConcurrentQueue<Guid?>(),
                new RetentionFaults(PendingAttachment: failing.Id));
            var worker = new AssistantRetentionJob(
                scopes,
                new TenantJobRunner(scopes, factory.Services.GetRequiredService<ILogger<TenantJobRunner>>()),
                clock,
                factory.Services.GetRequiredService<IOptions<AssistantOptions>>(),
                factory.Services.GetRequiredService<ILogger<AssistantRetentionJob>>());

            await worker.RunAsync(Ct);

            using (var scope = factory.Services.CreateScope())
            {
                using var tenantScope = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenant);
                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                Assert.True(await db.Set<AssistantAttachment>().AnyAsync(row => row.Id == failing.Id, Ct));
                Assert.False(await db.Set<AssistantAttachment>().AnyAsync(row => row.Id == purged.Id, Ct));
            }
            await AssistantReleasedFiles.AssertGoneAsync(factory.Services, keys[1]);
            await using (var kept = await files.OpenReadAsync(keys[0], Ct))
                Assert.NotNull(kept);
        }
        finally
        {
            foreach (var key in keys)
                await files.DeleteAsync(key, Ct);
        }
    }

    /// <summary>
    /// Un archivo que soltó la versión anterior, que no dejaba aviso, o cuyo aviso se perdió con la cola: la pasada diaria lo vuelve a pedir,
    /// también si en esa organización falla la lista de los adjuntos pendientes.
    /// </summary>
    [Fact]
    public async Task The_daily_run_requests_again_the_released_files_nobody_deleted_even_if_another_listing_fails()
    {
        using var client = AssistantTestData.Client(factory);
        var account = await AccountJourney.RegisterAsync(factory, client, Ct);
        var tenant = await AssistantTestData.ActiveTenantAsync(client);
        var files = factory.Services.GetRequiredService<IFileStore>();
        var maintenance = factory.Services.GetRequiredService<IFileStoreMaintenance>();
        var clock = factory.Services.GetRequiredService<TimeProvider>();

        await using var stream = new MemoryStream([8, 9, 1]);
        var stored = await files.PutAsync(new FileObject(Guid.NewGuid(), "image/png", 3, "assistant"), stream, Ct);
        try
        {
            await maintenance.ConfirmAsync(stored.StorageKey, "assistant", Ct);
            var cleanup = AssistantFileCleanup.Create(Guid.NewGuid(), account.UserId, stored.StorageKey, clock.GetUtcNow().UtcDateTime);
            using (var scope = factory.Services.CreateScope())
            {
                using var tenantScope = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenant);
                await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
                {
                    scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Add(cleanup);
                    return Task.FromResult(Result.Success());
                }, CommitPolicy.OnSuccess, Ct);
            }
            var scopes = new CountingScopeFactory(factory.Services.GetRequiredService<IServiceScopeFactory>(), new ConcurrentQueue<Guid?>(),
                new RetentionFaults(PendingListingTenant: tenant));
            var worker = new AssistantRetentionJob(
                scopes,
                new TenantJobRunner(scopes, factory.Services.GetRequiredService<ILogger<TenantJobRunner>>()),
                clock,
                factory.Services.GetRequiredService<IOptions<AssistantOptions>>(),
                factory.Services.GetRequiredService<ILogger<AssistantRetentionJob>>());

            await worker.RunAsync(Ct);

            await AssistantReleasedFiles.AssertGoneAsync(factory.Services, stored.StorageKey);
        }
        finally
        {
            await files.DeleteAsync(stored.StorageKey, Ct);
        }
    }

    [Fact]
    public async Task Unconfirmed_file_cleanup_preserves_unverified_candidates_when_the_search_fails()
    {
        var files = factory.Services.GetRequiredService<IFileStore>();
        var root = factory.Services.GetRequiredService<IOptions<LocalFileStoreOptions>>().Value.RootPath;
        var now = factory.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;

        await using var stream = new MemoryStream([9, 8, 7]);
        var candidate = await files.PutAsync(new FileObject(Guid.NewGuid(), "image/png", 3, "assistant"), stream, Ct);
        try
        {
            File.SetLastWriteTimeUtc(Path.Combine(root, candidate.StorageKey + ".assistant.unconfirmed"), now.AddHours(-25));

            var checkedScopes = new ConcurrentQueue<Guid?>();
            var countingScopes = new CountingScopeFactory(
                factory.Services.GetRequiredService<IServiceScopeFactory>(), checkedScopes, new RetentionFaults(StorageCheck: true));
            var runner = new TenantJobRunner(
                countingScopes, factory.Services.GetRequiredService<ILogger<TenantJobRunner>>());
            var worker = new AssistantRetentionJob(
                countingScopes,
                runner,
                factory.Services.GetRequiredService<TimeProvider>(),
                factory.Services.GetRequiredService<IOptions<AssistantOptions>>(),
                factory.Services.GetRequiredService<ILogger<AssistantRetentionJob>>());

            await worker.RunAsync(Ct);

            await using var preserved = await files.OpenReadAsync(candidate.StorageKey, Ct);
            Assert.NotNull(preserved);
        }
        finally
        {
            await files.DeleteAsync(candidate.StorageKey, Ct);
        }
    }

    /// <summary>
    /// Unos pocos archivos que el almacén no deja borrar no traban a los demás, aunque sean los primeros: cada aviso toma una tanda al azar.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Files_that_cannot_be_deleted_do_not_block_the_others(bool platform)
    {
        using var client = AssistantTestData.Client(factory);
        var account = await AccountJourney.RegisterAsync(factory, client, Ct);
        Guid? tenantId = platform ? null : await OrganizationJourney.StageAsync(factory, account, "Retención de archivos", Ct);
        var createdAtUtc = factory.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime.AddDays(-1);
        var ids = Enumerable.Range(0, 2 * AssistantRetentionService.FilesPerNotice).Select(_ => Guid.NewGuid()).Order().ToArray();
        using var scope = factory.Services.CreateScope();
        var services = scope.ServiceProvider;
        using var tenant = tenantId is { } organizationId ? services.GetRequiredService<ITenantScope>().Enter(organizationId) : null;
        var db = services.GetRequiredService<ApplicationDbContext>();
        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            foreach (var id in ids)
            {
                if (platform) db.Add(PlatformAssistantFileCleanup.Create(id, account.UserId, id.ToString("N"), createdAtUtc));
                else db.Add(AssistantFileCleanup.Create(id, account.UserId, id.ToString("N"), createdAtUtc));
            }
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        db.ChangeTracker.Clear();

        // Alcanzan para que un aviso que empezara siempre por ellos se rindiera sin borrar ninguno.
        var stuck = ids[..AssistantRetentionService.FailuresToStop];
        var store = new BlockedDeletes(factory.Services.GetRequiredService<IFileStore>(), [.. stuck.Select(id => id.ToString("N"))]);
        for (var notice = 0; notice < 50 && (await PendingAsync()).Length > stuck.Length; notice++)
        {
            var failure = await Record.ExceptionAsync(() => AssistantReleasedFiles.DeliverAsync(factory.Services, tenantId, store));
            Assert.True(failure is null or IOException, failure?.ToString());
        }

        Assert.Equal(stuck, await PendingAsync());

        store.Blocked = false;
        // Dos copias toman a la vez avisos del mismo alcance: ninguna falla por lo que ya borró la otra.
        await Task.WhenAll(AssistantReleasedFiles.DeliverAsync(factory.Services, tenantId, store),
            AssistantReleasedFiles.DeliverAsync(factory.Services, tenantId, store));
        Assert.Empty(await PendingAsync());

        Task<Guid[]> PendingAsync() => platform
            ? db.Set<PlatformAssistantFileCleanup>().Where(row => row.OwnerUserId == account.UserId)
                .OrderBy(row => row.Id).Select(row => row.Id).ToArrayAsync(Ct)
            : db.Set<AssistantFileCleanup>().Where(row => row.OwnerUserId == account.UserId)
                .OrderBy(row => row.Id).Select(row => row.Id).ToArrayAsync(Ct);
    }

    private sealed class BlockedDeletes(IFileStore inner, string[] keys) : IFileStore
    {
        public bool Blocked { get; set; } = true;

        public Task<StoredObject> PutAsync(FileObject file, Stream content, CancellationToken cancellationToken) =>
            inner.PutAsync(file, content, cancellationToken);

        public Task<Stream?> OpenReadAsync(string storageKey, CancellationToken cancellationToken) =>
            inner.OpenReadAsync(storageKey, cancellationToken);

        public Task DeleteAsync(string storageKey, CancellationToken cancellationToken) => Blocked && keys.Contains(storageKey)
            ? throw new IOException("Simulated storage failure.")
            : inner.DeleteAsync(storageKey, cancellationToken);
    }

    private sealed record RetentionFaults(bool StorageCheck = false, Guid? PendingAttachment = null, Guid? PendingListingTenant = null);

    private sealed class CountingScopeFactory(
        IServiceScopeFactory inner,
        ConcurrentQueue<Guid?> checkedScopes,
        RetentionFaults faults) : IServiceScopeFactory
    {
        public IServiceScope CreateScope() => new CountingScope(inner.CreateScope(), checkedScopes, faults);
    }

    private sealed class CountingScope(
        IServiceScope inner,
        ConcurrentQueue<Guid?> checkedScopes,
        RetentionFaults faults) : IServiceScope, IAsyncDisposable
    {
        public IServiceProvider ServiceProvider { get; } =
            new CountingServiceProvider(inner.ServiceProvider, checkedScopes, faults);

        public void Dispose() => inner.Dispose();

        public ValueTask DisposeAsync() =>
            inner is IAsyncDisposable asyncDisposable ? asyncDisposable.DisposeAsync() : ValueTask.CompletedTask;
    }

    private sealed class CountingServiceProvider(
        IServiceProvider inner,
        ConcurrentQueue<Guid?> checkedScopes,
        RetentionFaults faults) : IServiceProvider
    {
        public object? GetService(Type serviceType) =>
            serviceType == typeof(IAssistantRetentionRepository)
                ? new CountingRetentionRepository(
                    inner.GetRequiredService<IAssistantRetentionRepository>(),
                    inner.GetRequiredService<ITenantContext>(),
                    checkedScopes,
                    faults)
                : serviceType == typeof(IAssistantRetentionService) && faults.PendingAttachment is { } attachment
                    ? new FailingRetentionService(inner.GetRequiredService<IAssistantRetentionService>(), attachment)
                    : inner.GetService(serviceType);
    }

    private sealed class FailingRetentionService(IAssistantRetentionService inner, Guid failOnAttachment) : IAssistantRetentionService
    {
        public Task<Result<int>> PurgeAsync(AssistantConversationRetentionRow candidate, DateTime cutoffUtc, CancellationToken ct) =>
            inner.PurgeAsync(candidate, cutoffUtc, ct);

        public Task<Result> RequestReleasedFilesAsync(CancellationToken ct) => inner.RequestReleasedFilesAsync(ct);

        public Task<Result> ConsumeAsync(DeleteReleasedAssistantFiles message, CancellationToken ct) => inner.ConsumeAsync(message, ct);

        public Task<Result<int>> PurgeUnboundAudioAsync(Guid requestId, DateTime beforeUtc, CancellationToken ct) =>
            inner.PurgeUnboundAudioAsync(requestId, beforeUtc, ct);

        public Task<Result<int>> PurgeUnboundAttachmentAsync(AssistantUnboundAttachmentRetentionRow candidate, CancellationToken ct) =>
            candidate.Id == failOnAttachment
                ? throw new InvalidOperationException("Simulated pending attachment purge failure.")
                : inner.PurgeUnboundAttachmentAsync(candidate, ct);
    }

    private sealed class CountingRetentionRepository(
        IAssistantRetentionRepository inner,
        ITenantContext tenant,
        ConcurrentQueue<Guid?> checkedScopes,
        RetentionFaults faults) : IAssistantRetentionRepository
    {
        public Task<IReadOnlyList<Guid>> ListDueTenantIdsAsync(DateTime cutoffUtc, DateTime unboundBeforeUtc, CancellationToken ct) =>
            inner.ListDueTenantIdsAsync(cutoffUtc, unboundBeforeUtc, ct);

        public Task<int> RetentionDaysAsync(CancellationToken ct) => inner.RetentionDaysAsync(ct);

        public Task<IReadOnlyList<AssistantConversationRetentionRow>> ListExpiredAsync(
            DateTime cutoffUtc, Guid? after, CancellationToken ct) => inner.ListExpiredAsync(cutoffUtc, after, ct);

        public Task<IReadOnlyList<AssistantFileCleanupRow>> SampleCleanupAsync(int limit, CancellationToken ct) => inner.SampleCleanupAsync(limit, ct);

        public Task<bool> HasCleanupAsync(CancellationToken ct) => inner.HasCleanupAsync(ct);

        public Task<IReadOnlyList<AssistantUnboundAttachmentRetentionRow>> ListUnboundAttachmentsAsync(DateTime createdBeforeUtc, Guid? after,
            CancellationToken ct) =>
            faults.PendingListingTenant is { } target && tenant.TenantId == target
                ? throw new InvalidOperationException("Simulated pending attachment listing failure.")
                : inner.ListUnboundAttachmentsAsync(createdBeforeUtc, after, ct);

        public Task RemoveCleanupAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct) => inner.RemoveCleanupAsync(ids, ct);

        public Task<IReadOnlyList<string>> ListReferencedStorageKeysAsync(
            IReadOnlyCollection<string> storageKeys, CancellationToken ct)
        {
            checkedScopes.Enqueue(tenant.TenantId);
            if (faults.StorageCheck) throw new InvalidOperationException("Simulated storage check failure.");
            return inner.ListReferencedStorageKeysAsync(storageKeys, ct);
        }
    }
}

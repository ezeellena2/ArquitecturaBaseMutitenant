using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Reflection;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.Isolation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Legal;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Legal;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Legal;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Infrastructure.Identity.Deletion;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Seed;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Legal;

/// <summary>El worker, la UoW, el contexto y RLS reales conservan el registro empresarial y eliminan sólo la copia personal.</summary>
public sealed partial class AccountDeletionTests
{
    [Fact]
    public async Task Deleting_the_account_replaces_the_shared_copy_and_the_business_keeps_its_row()
    {
        await using var setup = await SharedDeletionSetup.CreateAsync(factory);
        var id = await setup.AddDealAsync();
        await setup.DeleteAsync();
        var saved = await setup.ReadDealAsync(id);
        Assert.Equal(("Resumen de negocio", DealStatus.Confirmed), (saved.Summary, saved.Status));
        Assert.Equal(FormattingTexts.DeletedAccount, saved.ConsumerName);
        var stored = await setup.StoredDealAsync(id);
        Assert.Null(stored.ConsumerName);
        Assert.True(stored.ConsumerCopyDeleted);
        await setup.AssertClosedAsync();
        await setup.AssertNoPersonalAuditAsync();
        var previousCulture = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
            Assert.Equal(FormattingTexts.DeletedAccount, (await setup.ReadDealAsync(id)).ConsumerName);
        }
        finally { CultureInfo.CurrentUICulture = previousCulture; }
    }

    [Fact]
    public async Task Repeating_the_initial_retained_participant_in_one_transaction_fixes_one_deadline()
    {
        await using var setup = await SharedDeletionSetup.CreateAsync(factory,
            new SharedRetentionPolicy(typeof(Deal), TimeSpan.FromDays(10)));
        var id = await setup.AddDealAsync();
        var deadline = setup.Clock.GetUtcNow().UtcDateTime.AddDays(10);
        await setup.RepeatParticipantAsync();
        Assert.Equal(deadline, Assert.Single(await setup.RetentionsAsync()).RetainUntilUtc);
        Assert.Equal(EngagementJourney.CopiedName, (await setup.ReadDealAsync(id)).ConsumerName);
        await setup.DeleteAsync();
        Assert.Equal(deadline, Assert.Single(await setup.RetentionsAsync()).RetainUntilUtc);
        setup.Clock.Advance(TimeSpan.FromDays(10) - TimeSpan.FromTicks(1));
        await setup.RunWorkerAsync();
        Assert.Equal(EngagementJourney.CopiedName, (await setup.ReadDealAsync(id)).ConsumerName);
        setup.Clock.Advance(TimeSpan.FromTicks(1));
        await setup.RunWorkerAsync();
        Assert.True((await setup.StoredDealAsync(id)).ConsumerCopyDeleted);
        var completed = Assert.Single(await setup.RetentionsAsync());
        Assert.Equal(deadline, completed.RetainUntilUtc);
        Assert.Equal(deadline, completed.CopyReplacedAtUtc);
    }

    [Fact]
    public async Task A_retained_shared_copy_is_replaced_only_when_its_period_ends()
    {
        await using var setup = await SharedDeletionSetup.CreateAsync(factory,
            new SharedRetentionPolicy(typeof(Deal), TimeSpan.FromDays(10)));
        var id = await setup.AddDealAsync();
        await setup.DeleteAsync();
        var retention = Assert.Single(await setup.RetentionsAsync());
        Assert.Equal("engagement.Deals", retention.EntityTypeKey);
        Assert.Equal(setup.Clock.GetUtcNow().UtcDateTime.AddDays(10), retention.RetainUntilUtc);
        Assert.Equal(EngagementJourney.CopiedName, (await setup.ReadDealAsync(id)).ConsumerName);
        setup.Clock.Advance(TimeSpan.FromDays(2));
        await setup.RepeatParticipantAsync();
        Assert.Equal(retention.RetainUntilUtc, Assert.Single(await setup.RetentionsAsync()).RetainUntilUtc);
        setup.Clock.Advance(TimeSpan.FromDays(8) - TimeSpan.FromTicks(1));
        await setup.RunWorkerAsync();
        Assert.Equal(EngagementJourney.CopiedName, (await setup.ReadDealAsync(id)).ConsumerName);
        setup.Clock.Advance(TimeSpan.FromTicks(1));
        await setup.RunWorkerAsync();
        Assert.True((await setup.StoredDealAsync(id)).ConsumerCopyDeleted);
        Assert.Equal(retention.RetainUntilUtc, Assert.Single(await setup.RetentionsAsync()).CopyReplacedAtUtc);
        setup.Clock.Advance(TimeSpan.FromDays(1));
        await setup.RepeatParticipantAsync();
        await setup.RunWorkerAsync();
        var repeated = Assert.Single(await setup.RetentionsAsync());
        Assert.Equal(retention.RetainUntilUtc, repeated.RetainUntilUtc);
        Assert.Equal(retention.RetainUntilUtc, repeated.CopyReplacedAtUtc);
        await setup.AssertNoPersonalAuditAsync();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Deleting_one_account_leaves_the_shared_data_of_others_intact(bool retained)
    {
        var policies = retained ? new[] { new SharedRetentionPolicy(typeof(Deal), TimeSpan.FromDays(1)) } : [];
        await using var setup = await SharedDeletionSetup.CreateAsync(factory, policies);
        using var other = await EngagementJourney.CreateAsync(setup.Factory);
        var ownId = await setup.AddDealAsync();
        var otherId = await setup.AddDealAsync(other.PersonalId, setup.Journey.BusinessA.Id, "Otra persona");
        await setup.DeleteAsync();
        if (retained)
        {
            setup.Clock.Advance(TimeSpan.FromDays(1));
            await setup.RunWorkerAsync();
        }
        Assert.Null((await setup.StoredDealAsync(ownId)).ConsumerName);
        var untouched = await setup.StoredDealAsync(otherId);
        Assert.Equal("Otra persona", untouched.ConsumerName);
        Assert.False(untouched.ConsumerCopyDeleted);
        Assert.Equal(DealStatus.Confirmed, untouched.Status);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_fixed_retention_survives_a_changed_or_removed_module_policy(bool removed)
    {
        await using var setup = await SharedDeletionSetup.CreateAsync(factory,
            new SharedRetentionPolicy(typeof(Deal), TimeSpan.FromDays(10)));
        var id = await setup.AddDealAsync();
        await setup.DeleteAsync();
        var original = Assert.Single(await setup.RetentionsAsync());
        setup.Clock.Advance(TimeSpan.FromDays(2));
        await using var changed = setup.Factory.Host.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IRetainedOnConsumerDeletion>();
            if (!removed) services.AddSingleton<IRetainedOnConsumerDeletion>(
                new SharedRetentionPolicy(typeof(Deal), TimeSpan.FromDays(1), "Test.ChangedRetention"));
        }));
        await using var scope = changed.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(setup.Journey.PersonalId);
        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            await services.GetServices<IAccountDeletionParticipant>().Single(row => row.GetType().Name == nameof(EngagementDeletionParticipant))
                .ExecuteAsync(new AccountDeletionContext(setup.Journey.Account.UserId, setup.Clock.GetUtcNow().UtcDateTime,
                    setup.Journey.PersonalId, TenantKind.Personal), ct);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        Assert.Equal(EngagementJourney.CopiedName, (await setup.ReadDealAsync(id)).ConsumerName);
        var saved = Assert.Single(await setup.RetentionsAsync());
        Assert.Equal((original.RetainUntilUtc, original.Reason), (saved.RetainUntilUtc, saved.Reason));
        setup.Clock.Advance(TimeSpan.FromDays(8));
        await setup.RunWorkerAsync();
        Assert.True((await setup.StoredDealAsync(id)).ConsumerCopyDeleted);
    }

    [Fact]
    public async Task An_absent_original_name_is_distinct_from_a_deleted_copy()
    {
        await using var setup = await SharedDeletionSetup.CreateAsync(factory);
        var id = await setup.AddDealAsync(consumerName: null);
        Assert.Null((await setup.ReadDealAsync(id)).ConsumerName);
        Assert.False((await setup.StoredDealAsync(id)).ConsumerCopyDeleted);
        await setup.DeleteAsync();
        Assert.Equal(FormattingTexts.DeletedAccount, (await setup.ReadDealAsync(id)).ConsumerName);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_soft_deleted_shared_row_also_loses_every_personal_copy(bool retained)
    {
        var policies = retained ? new[] { new SharedRetentionPolicy(typeof(RetainedSharedRecord), TimeSpan.FromDays(1)) } : [];
        await using var setup = await SharedDeletionSetup.CreateAsync(factory, policies);
        var id = await setup.AddSoftDeletedAsync();
        await setup.DeleteAsync();
        if (retained)
        {
            var before = await setup.StoredSoftDeletedAsync(id);
            Assert.Equal(EngagementJourney.CopiedName, before.ConsumerName);
            Assert.Equal(SharedDeletionSetup.CopiedNote, before.ConsumerNote);
            setup.Clock.Advance(TimeSpan.FromDays(1));
            await setup.RunWorkerAsync();
        }
        var saved = await setup.StoredSoftDeletedAsync(id);
        Assert.True(saved.IsDeleted);
        Assert.NotNull(saved.DeletedAtUtc);
        Assert.Null(saved.ConsumerName);
        Assert.Null(saved.ConsumerNote);
        Assert.True(saved.ConsumerCopyDeleted);
        Assert.Equal("Resumen de negocio conservado", saved.Summary);
        await setup.AssertNoPersonalAuditAsync();
    }

    [Fact]
    public async Task Retention_processing_skips_a_locked_row_and_retries_it_once()
    {
        await using var setup = await SharedDeletionSetup.CreateAsync(factory,
            new SharedRetentionPolicy(typeof(Deal), TimeSpan.FromDays(1)));
        var id = await setup.AddDealAsync();
        await setup.DeleteAsync();
        setup.Clock.Advance(TimeSpan.FromDays(1));
        var retention = Assert.Single(await setup.RetentionsAsync());
        var work = new ConsumerDataRetentionRow(retention.Id, setup.Journey.PersonalId, retention.RetainUntilUtc);
        var locked = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var holding = HoldRetentionAsync();
        try
        {
            await locked.Task.WaitAsync(TimeSpan.FromSeconds(10), Ct);
            await setup.ProcessRetentionAsync(work);
            Assert.False((await setup.StoredDealAsync(id)).ConsumerCopyDeleted);
        }
        finally { release.TrySetResult(true); await holding; }
        await setup.ProcessRetentionAsync(work);
        await setup.ProcessRetentionAsync(work);
        Assert.True((await setup.StoredDealAsync(id)).ConsumerCopyDeleted);
        Assert.Equal(setup.Clock.GetUtcNow().UtcDateTime, Assert.Single(await setup.RetentionsAsync()).CopyReplacedAtUtc);

        async Task HoldRetentionAsync()
        {
            await using var scope = setup.Factory.Services.CreateAsyncScope();
            var services = scope.ServiceProvider;
            using var tenant = services.GetRequiredService<ITenantScope>().Enter(work.ConsumerTenantId);
            await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            {
                Assert.NotNull(await services.GetRequiredService<IConsumerDataRetentionRepository>()
                    .GetForProcessingAsync(work, setup.Clock.GetUtcNow().UtcDateTime, ct));
                locked.TrySetResult(true);
                await release.Task.WaitAsync(ct);
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
        }
    }

    /// <summary>
    /// La baja deja un solo aviso para la fecha en que termina la retención, sean cuantas sean las copias, y ese aviso las recorre en páginas
    /// de cien hasta terminarlas.
    /// </summary>
    [Theory]
    [InlineData(100)]
    [InlineData(101)]
    public async Task One_notice_replaces_every_expired_copy_of_the_person(int copies)
    {
        await using var setup = await SharedDeletionSetup.CreateAsync(factory, new SharedRetentionPolicy(typeof(Deal), TimeSpan.FromDays(1)));
        await setup.AddDealsAsync(copies);
        await setup.DeleteAsync();
        var untilUtc = setup.Clock.GetUtcNow().UtcDateTime.AddDays(1);
        var notice = Assert.Single(await ScheduledNotices.ListAsync<ProcessAccountDeletion>(factory, "identity.process-account-deletion",
            row => row.SubjectId == setup.Journey.PersonalId, Ct)).Message;
        Assert.Equal(AccountDeletionStage.RetainedCopies, notice.Stage);
        Assert.InRange(notice.DueUtc, untilUtc, untilUtc.AddSeconds(1));
        setup.Clock.Advance(TimeSpan.FromDays(1));

        await setup.RunWorkerAsync();

        var retentions = await setup.RetentionsAsync();
        Assert.Equal(copies, retentions.Count);
        Assert.All(retentions, row => Assert.NotNull(row.CopyReplacedAtUtc));
    }

    /// <summary>
    /// Una persona puede tener miles de copias, por ejemplo una por mensaje: la baja mira sus plazos una vez, y no de a una, que no entraría en
    /// el plazo del aviso.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_copies_of_a_person_never_multiply_the_queries_of_their_deletion(bool retained)
    {
        var sql = new QueryCounter();
        await using var setup = await SharedDeletionSetup.CreateAsync(factory,
            services => services.AddDbContext<ApplicationDbContext>(options => options.AddInterceptors(sql)),
            retained ? [new SharedRetentionPolicy(typeof(Deal), TimeSpan.FromDays(10))] : []);
        await setup.AddDealsAsync(1);
        var one = await setup.CountParticipantQueriesAsync(sql);
        await setup.AddDealsAsync(20);

        Assert.Equal(one, await setup.CountParticipantQueriesAsync(sql));
        Assert.Equal(retained ? 21 : 0, (await setup.RetentionsAsync()).Count);
    }

    /// <summary>
    /// Las copias que no se pueden reemplazar se deshacen solas: las demás siguen, también las de la página que viene. Ellas esperan juntas su
    /// próximo intento, con un solo aviso, y uno repetido no lo adelanta ni deja otro.
    /// </summary>
    [Fact]
    public async Task A_copy_that_reverts_waits_for_its_next_attempt_and_never_stops_the_others()
    {
        var failing = new FailingCopies();
        await using var setup = await SharedDeletionSetup.CreateAsync(factory, services =>
        {
            services.RemoveAll<IConsumerCopyDeletion>();
            services.AddScoped<IConsumerCopyDeletion>(provider =>
                new FailingCopyDeletion(provider.GetRequiredService<EngagementCopyDeletion>(), failing));
        }, new SharedRetentionPolicy(typeof(Deal), TimeSpan.FromDays(1)));
        await setup.AddDealsAsync(101);
        await setup.DeleteAsync();
        setup.Clock.Advance(TimeSpan.FromDays(1));
        failing.EntityIds = [.. (await setup.RetentionsAsync()).Take(2).Select(row => row.EntityId)];
        var nowUtc = setup.Clock.GetUtcNow().UtcDateTime;
        var notice = new ProcessAccountDeletion(AccountDeletionStage.RetainedCopies, setup.Journey.PersonalId, nowUtc);

        for (var delivery = 0; delivery < 2; delivery++) Assert.True((await DueDeletions.ConsumeAsync(setup.Factory.Services, notice, Ct)).IsSuccess);

        Assert.Equal(2, failing.Attempts);
        var next = Assert.Single(await ScheduledNotices.ListAsync<ProcessAccountDeletion>(factory, "identity.process-account-deletion",
            row => row.SubjectId == setup.Journey.PersonalId && row.DueUtc > nowUtc.AddMinutes(1), Ct)).Message;
        Assert.InRange(next.DueUtc, nowUtc.AddHours(1), nowUtc.AddHours(1).AddSeconds(1));
        var pending = (await setup.RetentionsAsync()).Where(row => row.CopyReplacedAtUtc is null).ToArray();
        Assert.Equal(failing.EntityIds.Order(), pending.Select(row => row.EntityId).Order());
        Assert.All(pending, row => Assert.Equal(next.DueUtc, row.RetryAtUtc));
        foreach (var id in failing.EntityIds) Assert.False((await setup.StoredDealAsync(id)).ConsumerCopyDeleted);
        failing.EntityIds = [];
        setup.Clock.Advance(TimeSpan.FromHours(1) + TimeSpan.FromSeconds(1));
        Assert.True((await DueDeletions.ConsumeAsync(setup.Factory.Services, next, Ct)).IsSuccess);
        Assert.All(await setup.RetentionsAsync(), row => Assert.NotNull(row.CopyReplacedAtUtc));
    }

    /// <summary>
    /// El reclamo de cuentas y las retenciones tienen avisos distintos: que uno falle no deja al otro sin correr. El que falla no se da por
    /// hecho, y la cola lo repite.
    /// </summary>
    [Fact]
    public async Task A_claim_that_fails_is_left_to_the_queue_and_does_not_stop_the_expired_retentions()
    {
        await using var setup = await SharedDeletionSetup.CreateAsync(factory,
            new SharedRetentionPolicy(typeof(Deal), TimeSpan.FromDays(1)));
        var id = await setup.AddDealAsync();
        await setup.DeleteAsync();
        setup.Clock.Advance(TimeSpan.FromDays(1));
        await using var broken = setup.Factory.Host.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IAccountDeletionRepository>();
            services.AddScoped(_ => DispatchProxy.Create<IAccountDeletionRepository, BrokenClaims>());
        }));

        var nowUtc = setup.Clock.GetUtcNow().UtcDateTime;
        var userId = setup.Journey.Account.UserId;

        await Assert.ThrowsAsync<InvalidOperationException>(() => DueDeletions.ConsumeAsync(broken.Services,
            new ProcessAccountDeletion(AccountDeletionStage.Account, userId, nowUtc), Ct));
        Assert.True((await DueDeletions.ConsumeAsync(broken.Services,
            new ProcessAccountDeletion(AccountDeletionStage.RetainedCopies, setup.Journey.PersonalId, nowUtc), Ct)).IsSuccess);

        Assert.True((await setup.StoredDealAsync(id)).ConsumerCopyDeleted);
        Assert.Equal(setup.Clock.GetUtcNow().UtcDateTime, Assert.Single(await setup.RetentionsAsync()).CopyReplacedAtUtc);
    }

    /// <summary>
    /// Dos ingresos durante la misma baja dejan dos pruebas de cancelación. Cancelar con una revoca la otra, aunque la baja
    /// siguiente se pida en el mismo instante. La que igual haya quedado, porque canceló una copia de la versión anterior, es de
    /// antes del pedido vigente y tampoco sirve.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_proof_from_a_cancelled_deletion_cannot_cancel_the_next_one(bool survivesTheCancellation)
    {
        await factory.Services.SeedDatabaseAsync(Ct);
        var clock = new FakeTimeProvider(factory.Services.GetRequiredService<TimeProvider>().GetUtcNow());
        await using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(clock);
        }));
        using var client = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var account = await AccountJourney.RegisterAsync(factory, client, Ct);
        client.DefaultRequestHeaders.Authorization = null;
        var tokens = host.Services.GetRequiredService<ISecureTokenGenerator>();
        var (used, other) = (tokens.Generate(), tokens.Generate());
        var issuedAtUtc = clock.GetUtcNow().UtcDateTime;
        await RequestAsync();
        await AddProofsAsync(used, other);
        using (var cancelled = await CancelAsync(used)) Assert.Equal(HttpStatusCode.OK, cancelled.StatusCode);
        if (survivesTheCancellation)
        {
            await AddProofsAsync(other);
            clock.Advance(TimeSpan.FromMinutes(1));
        }

        await RequestAsync();
        using var rejected = await CancelAsync(other);

        Assert.Equal(HttpStatusCode.Forbidden, rejected.StatusCode);
        using var problem = await rejected.Content.ReadFromJsonAsync<JsonDocument>(Ct);
        Assert.Equal(AccountDeletionErrors.CancelProofInvalid.Code, problem!.RootElement.GetProperty("code").GetString());
        await using var check = host.Services.CreateAsyncScope();
        Assert.Equal(UserStatus.PendingDeletion,
            (await check.ServiceProvider.GetRequiredService<IUserRepository>().GetByIdAsync(account.UserId, Ct))!.Status);

        Task<HttpResponseMessage> CancelAsync(string proof) =>
            AccountJourney.PostAsync(client, "/api/auth/deletion/cancel", new { cancelTicket = proof }, Ct);

        Task RequestAsync() => InTransactionAsync(async (services, ct) => Assert.True((await services
            .GetRequiredService<IUserRepository>().RequestDeletionAsync(account.UserId, "Prueba", clock.GetUtcNow().UtcDateTime, 30, ct)).IsSuccess));

        Task AddProofsAsync(params string[] proofs) => InTransactionAsync(async (services, ct) =>
        {
            var tickets = services.GetRequiredService<IAccountDeletionCancelTicketRepository>();
            foreach (var hash in proofs.Select(tokens.Hash))
                if (await tickets.GetByHashAsync(hash, ct) is null)
                    tickets.Add(AccountDeletionCancelTicket.Issue(account.UserId, hash, issuedAtUtc, "/connect/authorize?client_id=web&access=consumer"));
        });

        async Task InTransactionAsync(Func<IServiceProvider, CancellationToken, Task> work)
        {
            await using var scope = host.Services.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            {
                await work(scope.ServiceProvider, ct);
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
        }
    }

    [Fact]
    public async Task Retention_policies_reject_invalid_period_reason_type_and_duplicate_types_as_configuration_bugs()
    {
        await using var setup = await SharedDeletionSetup.CreateAsync(factory);
        await using var scope = setup.Factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var database = services.GetRequiredService<ApplicationDbContext>();
        var tenant = services.GetRequiredService<ITenantContext>();
        foreach (var policy in new[]
        {
            new SharedRetentionPolicy(typeof(Deal), TimeSpan.Zero),
            new SharedRetentionPolicy(typeof(Widget), TimeSpan.FromDays(1)),
            new SharedRetentionPolicy(typeof(Deal), TimeSpan.FromDays(1), "Un motivo con datos personales"),
        }) Assert.Throws<InvalidOperationException>(() => new EngagementCopyDeletion(database, tenant, [policy]));
        var valid = new SharedRetentionPolicy(typeof(Deal), TimeSpan.FromDays(1));
        Assert.Throws<InvalidOperationException>(() => new EngagementCopyDeletion(database, tenant, [valid, valid]));
    }

    private sealed record SharedRetentionPolicy(Type EntityType, TimeSpan RetentionPeriod,
        string Reason = "Test.LegalRetention") : IRetainedOnConsumerDeletion;

    private sealed class FailingCopies
    {
        internal HashSet<Guid> EntityIds { get; set; } = [];
        internal int Attempts { get; set; }
    }

    private sealed class FailingCopyDeletion(IConsumerCopyDeletion real, FailingCopies failing) : IConsumerCopyDeletion
    {
        public Task ReplaceAsync(string entityTypeKey, Guid entityId, Guid consumerTenantId, Guid businessTenantId, CancellationToken cancellationToken)
        {
            if (!failing.EntityIds.Contains(entityId)) return real.ReplaceAsync(entityTypeKey, entityId, consumerTenantId, businessTenantId, cancellationToken);
            failing.Attempts++;
            throw new InvalidOperationException("Simulated copy failure.");
        }
    }

    public class BrokenClaims : DispatchProxy
    {
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
            throw new InvalidOperationException("Simulated claim failure.");
    }

    private sealed class SharedDeletionSetup(EngagementFactory engagement, EngagementJourney journey,
        FakeTimeProvider clock) : IAsyncDisposable
    {
        internal const string CopiedNote = "Dato personal copiado para probar su borrado";
        internal EngagementFactory Factory => engagement;
        internal EngagementJourney Journey => journey;
        internal FakeTimeProvider Clock => clock;

        internal static Task<SharedDeletionSetup> CreateAsync(ApiFactory database, params SharedRetentionPolicy[] policies) =>
            CreateAsync(database, _ => { }, policies);

        internal static async Task<SharedDeletionSetup> CreateAsync(ApiFactory database, Action<IServiceCollection> configure,
            params SharedRetentionPolicy[] policies)
        {
            var now = database.Services.GetRequiredService<TimeProvider>().GetUtcNow();
            var clock = new FakeTimeProvider(now.AddTicks(-(now.Ticks % TimeSpan.TicksPerMicrosecond)));
            var engagement = new EngagementFactory(database)
            {
                ConfigureServices = services =>
                {
                    DueDeletions.UseClock(services, clock);
                    foreach (var policy in policies) services.AddSingleton<IRetainedOnConsumerDeletion>(policy);
                    configure(services);
                },
            };
            try
            {
                await engagement.InitializeAsync();
                return new SharedDeletionSetup(engagement, await EngagementJourney.CreateAsync(engagement), clock);
            }
            catch { await engagement.DisposeAsync(); throw; }
        }

        internal Task<Guid> AddDealAsync(string? consumerName = EngagementJourney.CopiedName) =>
            AddDealAsync(journey.PersonalId, journey.BusinessA.Id, consumerName);

        internal async Task<Guid> AddDealAsync(Guid consumerId, Guid businessId, string? consumerName)
        {
            await using var scope = engagement.Services.CreateAsyncScope();
            var services = scope.ServiceProvider;
            services.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(consumerId, TenantKind.Personal);
            var deal = Deal.Request(businessId, "Resumen de negocio", consumerName);
            await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(ct =>
            {
                services.GetRequiredService<ApplicationDbContext>().Set<Deal>().Add(deal);
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, Ct);
            // Conservar un estado empresarial distinto permite detectar un barrido destructivo.
            await using var businessScope = engagement.Services.CreateAsyncScope();
            var business = businessScope.ServiceProvider;
            using var tenant = business.GetRequiredService<ITenantScope>().Enter(businessId);
            await business.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            {
                var saved = await business.GetRequiredService<ApplicationDbContext>().Set<Deal>().SingleAsync(row => row.Id == deal.Id, ct);
                Assert.True(saved.Transition(DealStatus.Confirmed, TenantKind.Business, businessId).IsSuccess);
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
            return deal.Id;
        }

        internal async Task AddDealsAsync(int count)
        {
            await using var scope = engagement.Services.CreateAsyncScope();
            var services = scope.ServiceProvider;
            services.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(journey.PersonalId, TenantKind.Personal);
            await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(ct =>
            {
                services.GetRequiredService<ApplicationDbContext>().Set<Deal>().AddRange(Enumerable.Range(0, count)
                    .Select(_ => Deal.Request(journey.BusinessA.Id, "Resumen de negocio", EngagementJourney.CopiedName)));
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, Ct);
        }

        internal async Task<Guid> AddSoftDeletedAsync()
        {
            await using var scope = engagement.Services.CreateAsyncScope();
            var services = scope.ServiceProvider;
            services.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(journey.PersonalId, TenantKind.Personal);
            var database = services.GetRequiredService<ApplicationDbContext>();
            var record = new RetainedSharedRecord(journey.BusinessA.Id, EngagementJourney.CopiedName, CopiedNote);
            var unit = services.GetRequiredService<IUnitOfWork>();
            await unit.ExecuteInTransactionAsync(ct =>
            {
                database.Set<RetainedSharedRecord>().Add(record);
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, Ct);
            await unit.ExecuteInTransactionAsync(ct =>
            {
                database.Set<RetainedSharedRecord>().Remove(record);
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, Ct);
            Assert.True(record.IsDeleted);
            Assert.False(await database.Set<RetainedSharedRecord>().AnyAsync(row => row.Id == record.Id, Ct));
            return record.Id;
        }

        internal async Task DeleteAsync()
        {
            await using var scope = engagement.Services.CreateAsyncScope();
            var services = scope.ServiceProvider;
            await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            {
                var account = await services.GetRequiredService<ApplicationDbContext>().Users.SingleAsync(row => row.Id == journey.Account.UserId, ct);
                Assert.True(account.RequestDeletion("Preparación de prueba de baja", clock.GetUtcNow().UtcDateTime.AddDays(-31), 30).IsSuccess);
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
            await RunWorkerAsync();
            await AssertClosedAsync();
        }

        internal Task RunWorkerAsync() => DueDeletions.RunAsync(engagement.Services, Ct);

        internal async Task RepeatParticipantAsync()
        {
            await using var scope = engagement.Services.CreateAsyncScope();
            var services = scope.ServiceProvider;
            using var tenant = services.GetRequiredService<ITenantScope>().Enter(journey.PersonalId);
            var participant = Assert.Single(services.GetServices<IAccountDeletionParticipant>(),
                row => row.GetType().Name == nameof(EngagementDeletionParticipant));
            await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            {
                var context = new AccountDeletionContext(journey.Account.UserId, clock.GetUtcNow().UtcDateTime,
                    journey.PersonalId, TenantKind.Personal);
                await participant.ExecuteAsync(context, ct);
                await participant.ExecuteAsync(context, ct);
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
        }

        /// <summary>Cuántas consultas hace el participante, sin contar el guardado.</summary>
        internal async Task<int> CountParticipantQueriesAsync(QueryCounter sql)
        {
            await using var scope = engagement.Services.CreateAsyncScope();
            var services = scope.ServiceProvider;
            using var tenant = services.GetRequiredService<ITenantScope>().Enter(journey.PersonalId);
            var participant = Assert.Single(services.GetServices<IAccountDeletionParticipant>().OfType<EngagementDeletionParticipant>());
            var queries = 0;
            Assert.True((await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            {
                sql.Target = services.GetRequiredService<ApplicationDbContext>();
                sql.Reset();
                await participant.ExecuteAsync(new AccountDeletionContext(journey.Account.UserId, clock.GetUtcNow().UtcDateTime, journey.PersonalId,
                    TenantKind.Personal), ct);
                queries = sql.Commands;
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct)).IsSuccess);
            return queries;
        }

        internal async Task ProcessRetentionAsync(ConsumerDataRetentionRow work)
        {
            await using var scope = engagement.Services.CreateAsyncScope();
            Assert.True((await scope.ServiceProvider.GetRequiredService<IAccountDeletionProcessingService>()
                .ProcessRetentionAsync(work, Ct)).IsSuccess);
        }

        internal async Task<IReadOnlyList<ConsumerDataRetention>> RetentionsAsync()
        {
            await using var scope = engagement.Services.CreateAsyncScope();
            return await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().ConsumerDataRetentions.AsNoTracking()
                .Where(row => row.ConsumerTenantId == journey.PersonalId).OrderBy(row => row.Id).ToArrayAsync(Ct);
        }

        internal async Task<DealResponse> ReadDealAsync(Guid id)
        {
            await using var scope = engagement.Services.CreateAsyncScope();
            using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(journey.BusinessA.Id);
            return (await scope.ServiceProvider.GetRequiredService<IDealReader>().FindAsync(id, Ct))!;
        }

        internal async Task<Deal> StoredDealAsync(Guid id)
        {
            await using var scope = engagement.Services.CreateAsyncScope();
            using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(journey.BusinessA.Id);
            return await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<Deal>().AsNoTracking()
                .SingleAsync(row => row.Id == id, Ct);
        }

        internal async Task<RetainedSharedRecord> StoredSoftDeletedAsync(Guid id)
        {
            await using var scope = engagement.Services.CreateAsyncScope();
            using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(journey.BusinessA.Id);
            return await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<RetainedSharedRecord>()
                .IgnoreQueryFilters(["SoftDelete"]).AsNoTracking().SingleAsync(row => row.Id == id, Ct);
        }

        internal async Task AssertClosedAsync()
        {
            await using var scope = engagement.Services.CreateAsyncScope();
            var database = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.Equal(UserStatus.Deleted, (await database.Users.AsNoTracking().SingleAsync(row => row.Id == journey.Account.UserId, Ct)).Status);
            Assert.Equal(TenantStatus.Closed, (await database.Tenants.AsNoTracking().SingleAsync(row => row.Id == journey.PersonalId, Ct)).Status);
        }

        internal async Task AssertNoPersonalAuditAsync()
        {
            foreach (var tenantId in new[] { journey.PersonalId, journey.BusinessA.Id })
            {
                await using var scope = engagement.Services.CreateAsyncScope();
                using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
                var changes = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<AuditEntry>()
                    .AsNoTracking().Where(row => row.EntityType == nameof(Deal) || row.EntityType == nameof(RetainedSharedRecord))
                    .Select(row => row.Changes).ToArrayAsync(Ct);
                Assert.All(changes, change =>
                {
                    Assert.DoesNotContain(EngagementJourney.CopiedName, change, StringComparison.Ordinal);
                    Assert.DoesNotContain(CopiedNote, change, StringComparison.Ordinal);
                });
            }
        }

        public async ValueTask DisposeAsync()
        {
            journey.Dispose();
            await engagement.DisposeAsync();
        }
    }
}

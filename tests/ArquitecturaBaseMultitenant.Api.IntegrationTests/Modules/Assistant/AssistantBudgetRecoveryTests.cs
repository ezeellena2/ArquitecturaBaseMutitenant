using System.Data.Common;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Queues;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;

/// <summary>
/// Los cortes del aviso del tope, sin ningún trabajo por reloj: la copia que se cae después de confirmar o a la mitad, dos copias a la vez,
/// la entrega repetida, la cola de RabbitMQ perdida y lo que quedó pendiente de antes. En todos sale una vez y no se pierde.
/// </summary>
public sealed class AssistantBudgetRecoveryTests
{
    private const string Contract = "assistant.recheck-budget-alerts";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Signals_of_a_copy_that_died_after_confirming_are_sent_once_by_the_two_that_start_next_even_if_repeated()
    {
        await using var world = await AssistantBudgetWorld.StartAsync(transport: false);
        var owner = await world.PersonAsync();
        var organizationId = await world.OrganizationAsync(owner, "Acme");
        await world.SetModuleAsync(organizationId, enabled: false);
        await world.SpendAsync(organizationId, owner.Id, 100);
        await world.SetAccountAsync(owner.Id, isActive: false);
        await world.SetModuleAsync(organizationId, enabled: true);
        await world.SetAccountAsync(owner.Id, isActive: true);
        Assert.Empty(await world.NoticesAsync(organizationId));

        // Dos cambios, y dos avisos con su propia señal: todo queda en la base hasta que otra copia lo publica.
        await using var first = world.NewHost();
        await using var second = world.NewHost();
        await Task.WhenAll(StartAsync(first), StartAsync(second));
        Assert.Equal([80, 100], (await world.WaitForNoticesAsync(organizationId, 2)).Select(notice => notice.Threshold));

        // Una copia guardó y se cortó antes de decírselo a RabbitMQ: cada entrega vuelve y se consume de nuevo.
        await world.ExecuteAsync($"""
            UPDATE dispatch.dispatch_effects f SET status = 'sending', resolved_at = NULL, attempt_token = gen_random_uuid(),
                lease_expires_at = now() - interval '1 minute'
            FROM dispatch.dispatch_events e WHERE e.contract = '{Contract}' AND (e.origin, e.effect_key, e.revision) = (f.origin, f.effect_key, f.revision);
            UPDATE dispatch.dispatch_events SET published_at = NULL, published_by = NULL WHERE contract = '{Contract}';
            SELECT pg_notify('dispatch_ready', '');
            """);
        await world.QuietAsync();
        Assert.Equal(2, (await world.NoticesAsync(organizationId)).Count);
        Assert.True(await world.ScalarAsync<long>($"""
            SELECT min(f.attempts)::bigint FROM dispatch.dispatch_effects f JOIN dispatch.dispatch_events e USING (origin, effect_key, revision)
            WHERE e.contract = '{Contract}'
            """) >= 2);
    }

    [Fact]
    public async Task A_signal_cut_before_saving_leaves_nothing_half_done_and_the_next_try_sends_the_notice()
    {
        var cut = new CutBeforeCommit();
        await using var world = await AssistantBudgetWorld.StartAsync(transport: false, cut.Install);
        var owner = await world.PersonAsync();
        var organizationId = await world.OrganizationAsync(owner, "Acme");
        await world.SetModuleAsync(organizationId, enabled: false);
        await world.SpendAsync(organizationId, owner.Id, 80);
        await world.SetModuleAsync(organizationId, enabled: true);
        var signal = new RecheckAssistantBudgetAlerts(AssistantBudgetRecheck.Alert,
            await world.ScalarAsync<Guid>($"""SELECT "Id" FROM platform."AssistantBudgetAlerts" WHERE "OrganizationId" = '{organizationId}'"""));

        cut.Arm();
        await Assert.ThrowsAsync<ExpectedCommitFailure>(() => ConsumeAsync(world.Host, signal));
        Assert.Empty(await world.NoticesAsync(organizationId));

        await Task.WhenAll(ConsumeAsync(world.Host, signal), ConsumeAsync(world.Host, signal));
        await ConsumeAsync(world.Host, signal);
        Assert.Single(await world.NoticesAsync(organizationId));

        // Por eso, si se corta, el transporte la repite en vez de dejarla para revisar.
        Assert.Equal(QueuedMessageInterruption.Retry, world.Host.Services.GetRequiredService<QueuedMessageCatalog>().All
            .Single(definition => definition.Identity == Contract).OnInterruption);
    }

    [Fact]
    public async Task What_the_lost_queue_and_the_previous_version_left_waiting_goes_out_once_when_a_copy_starts()
    {
        await using var world = await AssistantBudgetWorld.StartAsync(transport: false);
        var owner = await world.PersonAsync();
        var lost = await world.OrganizationAsync(owner, "Con la cola perdida");
        await world.SetModuleAsync(lost, enabled: false);
        await world.SpendAsync(lost, owner.Id, 80);
        await world.SetModuleAsync(lost, enabled: true);
        var old = await world.OrganizationAsync(owner, "De antes de las señales");
        await StageWithoutSignalAsync(world, old, monthsAgo: 0);
        var closed = await world.OrganizationAsync(owner, "Del mes pasado");
        await StageWithoutSignalAsync(world, closed, monthsAgo: 1);

        // RabbitMQ confirmó las señales y perdió la cola: para la base ya salieron, y nadie las va a recibir.
        await world.ExecuteAsync("UPDATE dispatch.dispatch_events SET published_at = now(), published_by = 1, attempts = 1");
        var restartedAt = await world.ScalarAsync<DateTime>("SELECT clock_timestamp()");
        await using var first = world.NewHost();
        await using var second = world.NewHost();
        await Task.WhenAll(StartAsync(first), StartAsync(second));
        Assert.Empty(await world.NoticesAsync(lost));

        await Task.WhenAll(RecoverAsync(first), RecoverAsync(second));
        await RecoverAsync(first);

        Assert.Single(await world.WaitForNoticesAsync(lost, 1, restartedAt));
        Assert.Single(await world.WaitForNoticesAsync(old, 1, restartedAt));
        Assert.Empty(await world.NoticesAsync(closed));
        Assert.Equal(1L, await world.ScalarAsync<long>($"""
            SELECT count(*) FROM platform."AssistantBudgetAlerts" a JOIN platform."AssistantBudgetMonths" m ON m."Id" = a."MonthId"
            WHERE a."OrganizationId" = '{closed}' AND a."EnqueuedAtUtc" IS NULL AND a."ExpiredAtUtc" = m."EndUtc"
            """));

        // La versión anterior puede dejar otro aviso mientras se despliega. Cada arranque agenda una sola vuelta más, para cuando ya no esté.
        Assert.Equal(3L, await world.ScalarAsync<long>($"""
            SELECT count(*) FROM dispatch.dispatch_events WHERE contract = '{Contract}'
              AND delivery_at BETWEEN now() + interval '50 minutes' AND now() + interval '1 hour'
            """));
        var late = await world.OrganizationAsync(owner, "Mientras se desplegaba");
        await StageWithoutSignalAsync(world, late, monthsAgo: 0);
        await ConsumeAsync(first, new RecheckAssistantBudgetAlerts(AssistantBudgetRecheck.All));
        Assert.Single(await world.WaitForNoticesAsync(late, 1, restartedAt));
        Assert.Single(await world.NoticesAsync(lost));
    }

    [Fact]
    public async Task A_notice_that_nobody_can_receive_waits_without_asking_the_database_again()
    {
        var queries = new AlertQueries();
        await using var world = await AssistantBudgetWorld.StartAsync(configure: queries.Install);
        var (owner, organizationId) = await world.StrandedAsync("Acme");
        await world.QuietAsync();
        var before = (queries.Count, await SignalsAsync());
        Assert.True(before.Count > 0);

        // Ni consultas a los avisos ni una señal que se vuelva a agendar sola, ahora o para más adelante.
        await Task.Delay(TimeSpan.FromSeconds(10), Ct);
        Assert.Equal(before, (queries.Count, await SignalsAsync()));
        Assert.Equal(0L, await world.ScalarAsync<long>($"SELECT count(*) FROM dispatch.dispatch_events WHERE contract = '{Contract}' AND delivery_at > now()"));

        await world.VerifyEmailAsync(owner, $"{Guid.NewGuid():N}@example.test");
        Assert.Single(await world.WaitForNoticesAsync(organizationId, 1));

        Task<long> SignalsAsync() => world.ScalarAsync<long>($"SELECT count(*) FROM dispatch.dispatch_events WHERE contract = '{Contract}'");
    }

    [Fact]
    public async Task A_notice_already_queued_is_never_repeated_whatever_happened_to_its_emails()
    {
        await using var world = await AssistantBudgetWorld.StartAsync();
        var owner = await world.PersonAsync();
        var organizationId = await world.OrganizationAsync(owner, "Acme");
        var ownerRole = await world.OwnerRoleAsync(organizationId);
        for (var other = 0; other < 2; other++)
        {
            var person = await world.PersonAsync();
            await AssistantBudgetWorld.SaveRolesAsync(owner, await world.AddMemberAsync(organizationId, person.Id), ownerRole);
        }

        await world.SpendAsync(organizationId, owner.Id, 80);
        var notices = await world.WaitForNoticesAsync(organizationId, 3);

        // Uno llegó, de otro no se sabe y el tercero falló. Después la limpieza diaria se lleva los correos.
        await SettleAsync(world, notices);
        Assert.Equal(["Failed", "Sent", "Uncertain"], await FinalStatesAsync(world, organizationId));
        await world.ExecuteAsync($"""DELETE FROM platform."OutboxMessages" WHERE "Id" IN ({string.Join(',', notices.Select(notice => $"'{notice.MessageId}'"))})""");
        var before = await world.ScalarAsync<long>("""SELECT count(*) FROM platform."AssistantBudgetDeliveries" """);

        await world.SetModuleAsync(organizationId, enabled: false);
        await world.SetModuleAsync(organizationId, enabled: true);
        await world.SetOrganizationAsync(organizationId, isActive: false);
        await world.SetOrganizationAsync(organizationId, isActive: true);
        await RecoverAsync(world.Host);
        await world.QuietAsync();

        Assert.Equal(before, await world.ScalarAsync<long>("""SELECT count(*) FROM platform."AssistantBudgetDeliveries" """));
        Assert.Empty(await world.NoticesAsync(organizationId));
    }

    [Fact]
    public async Task Losing_access_between_queueing_and_sending_blocks_the_email_and_getting_it_back_does_not_send_another()
    {
        await using var world = await AssistantBudgetWorld.StartAsync();
        var owner = await world.PersonAsync();
        var organizationId = await world.OrganizationAsync(owner, "Acme");
        await world.SpendAsync(organizationId, owner.Id, 80);
        var notice = Assert.Single(await world.WaitForNoticesAsync(organizationId, 1));
        Assert.True(await AllowsAsync());

        await world.SetAccountAsync(owner.Id, isActive: false);
        Assert.False(await AllowsAsync());
        await world.SetAccountAsync(owner.Id, isActive: true);

        Assert.Equal([notice], await world.WaitForNoticesAsync(organizationId, 1));
        Assert.True(await AllowsAsync());

        async Task<bool> AllowsAsync()
        {
            await using var scope = world.Host.Services.CreateAsyncScope();
            return await scope.ServiceProvider.GetServices<IEmailDispatchPolicy>().Single(policy => policy.Key == "assistant.budget")
                .AllowsAsync(notice.MessageId, organizationId, notice.To, Ct);
        }
    }

    /// <summary>Un aviso como los que guardaba la versión anterior: pendiente y sin ninguna señal.</summary>
    private static Task StageWithoutSignalAsync(AssistantBudgetWorld world, Guid organizationId, int monthsAgo) =>
        world.SaveAsync((services, _) =>
        {
            var nowUtc = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
            var startUtc = new DateTime(nowUtc.Year, nowUtc.Month, 1, 0, 0, 0, DateTimeKind.Utc).AddMonths(-monthsAgo);
            var month = AssistantBudgetMonth.Create(organizationId, DateOnly.FromDateTime(startUtc), "UTC", startUtc, startUtc.AddMonths(1));
            services.GetRequiredService<ApplicationDbContext>().AddRange(month, AssistantBudgetAlert.Create(organizationId, month.Id,
                AssistantKeyFunding.OwnKey, 80, AssistantBudgetWorld.Usd(80), AssistantBudgetWorld.Usd(100)));
            return Task.CompletedTask;
        });

    private static async Task SettleAsync(AssistantBudgetWorld world, IReadOnlyList<AssistantBudgetWorld.Notice> notices)
    {
        OutboxAttemptOutcome[] outcomes = [OutboxAttemptOutcome.Accepted, OutboxAttemptOutcome.Uncertain, OutboxAttemptOutcome.Rejected];
        await world.SaveAsync(async (services, ct) =>
        {
            var db = services.GetRequiredService<ApplicationDbContext>();
            var nowUtc = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
            foreach (var (notice, outcome) in notices.Zip(outcomes))
            {
                var message = await db.OutboxMessages.SingleAsync(row => row.Id == notice.MessageId, ct);
                var lease = Guid.NewGuid();
                message.TryClaim(lease, nowUtc, TimeSpan.FromMinutes(1), 1);
                Assert.True(message.TryComplete(lease, outcome, null, null, nowUtc, TimeSpan.FromMinutes(1), 1));
            }
        });
        await world.SaveAsync(async (services, ct) =>
        {
            foreach (var observer in services.GetServices<IOutboxDeliveryObserver>().Where(item => item.Key == OutboxChannel.Email && item.ObservesSettlements))
                foreach (var notice in notices)
                    await observer.RecordSettlementAsync(notice.MessageId, ct);
        });
    }

    private static async Task<string?[]> FinalStatesAsync(AssistantBudgetWorld world, Guid organizationId)
    {
        await using var scope = world.Host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        return [.. (await (from delivery in db.Set<AssistantBudgetDelivery>().AsNoTracking()
                           join alert in db.Set<AssistantBudgetAlert>() on delivery.AlertId equals alert.Id
                           where alert.OrganizationId == organizationId
                           select delivery.FinalStatus).ToArrayAsync(Ct)).Select(status => status?.ToString()).Order(StringComparer.Ordinal)];
    }

    private static async Task StartAsync(WebApplicationFactory<Program> host)
    {
        using var client = host.CreateClient();
        using var health = await client.GetAsync("/health", Ct);
        Assert.True(health.IsSuccessStatusCode);
    }

    /// <summary>Lo que corre cada copia al arrancar fuera de las pruebas, con los demás participantes.</summary>
    private static async Task RecoverAsync(WebApplicationFactory<Program> host)
    {
        await using var scope = host.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<StartupRecoveryCoordinator>()
            .ExecuteAsync(scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime, Ct);
    }

    private static async Task ConsumeAsync(WebApplicationFactory<Program> host, RecheckAssistantBudgetAlerts signal)
    {
        await using var scope = host.Services.CreateAsyncScope();
        Assert.True((await scope.ServiceProvider.GetRequiredService<IAssistantBudgetAlertService>().ConsumeAsync(signal, Ct)).IsSuccess);
    }

    /// <summary>Cuántas veces la copia leyó o tocó los avisos del tope.</summary>
    private sealed class AlertQueries : DbCommandInterceptor
    {
        private int _count;

        public int Count => Volatile.Read(ref _count);

        public void Install(IWebHostBuilder builder) => builder.ConfigureTestServices(services =>
            services.AddDbContext<ApplicationDbContext>(options => options.AddInterceptors(this)));

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData,
            InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("AssistantBudgetAlerts", StringComparison.Ordinal)) Interlocked.Increment(ref _count);
            return ValueTask.FromResult(result);
        }
    }

    /// <summary>La copia se corta una vez, con el correo y el aviso ya escritos y sin confirmar.</summary>
    private sealed class CutBeforeCommit : DbTransactionInterceptor
    {
        private int _armed;

        public void Arm() => Interlocked.Exchange(ref _armed, 1);

        public void Install(IWebHostBuilder builder) => builder.ConfigureTestServices(services =>
            services.AddDbContext<ApplicationDbContext>(options => options.AddInterceptors(this)));

        public override ValueTask<InterceptionResult> TransactionCommittingAsync(DbTransaction transaction, TransactionEventData eventData,
            InterceptionResult result, CancellationToken cancellationToken = default) =>
            eventData.Context?.ChangeTracker.Entries<AssistantBudgetDelivery>().Any() == true && Interlocked.Exchange(ref _armed, 0) == 1
                ? throw new ExpectedCommitFailure()
                : ValueTask.FromResult(result);
    }
}

using System.Data.Common;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>
/// Los cortes del retiro (trabajo 13), sin ningún trabajo por reloj: la copia que se cae antes o después de pedirle a Meta, las señales
/// repetidas, la cola perdida y lo que dejó la versión anterior. En todos se retira una vez y no se pierde.
/// </summary>
public sealed class WhatsAppFlowRetirementRecoveryTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_turn_cut_before_or_after_asking_meta_is_finished_by_its_own_signal_without_asking_twice(bool asked)
    {
        var beforeAsking = new CutBeforeAsking();
        var afterAsking = new CutBeforeCommit(context => context.ChangeTracker.Entries<WhatsAppFlowBinding>()
            .Any(entry => entry.Entity.DeprecationState == WhatsAppFlowDeprecationState.Deprecated));
        await using var world = await FlowRetirementWorld.StartAsync(transport: false, builder =>
        {
            beforeAsking.Install(builder);
            afterAsking.Install(builder);
        });
        var organization = await world.OrganizationAsync();
        var form = Guid.CreateVersion7();
        var flow = await world.FlowAsync(organization, form);
        await FlowRetirementWorld.ConsumeAsync(world.Host, new(organization.Id, WhatsAppFlowDeprecationSignal.Form, form));

        // La copia se cae con el turno reservado: antes de llamar a Meta, o después de que Meta recibió el pedido y sin guardar que salió.
        if (asked) afterAsking.Arm();
        else beforeAsking.Arm();
        await Assert.ThrowsAsync<ExpectedCommitFailure>(() =>
            FlowRetirementWorld.ConsumeAsync(world.Host, new(organization.Id, WhatsAppFlowDeprecationSignal.Due)));
        Assert.True((await world.ReadAsync(flow)).DeprecationInFlight);
        Assert.Equal(asked ? 1 : 0, world.AskedFor(flow));
        world.Meta.CheckResult = asked ? WhatsAppFlowDeprecationCheck.Deprecated : WhatsAppFlowDeprecationCheck.Published;

        // Otra copia toma lo que quedó. Mientras el turno está reservado nadie lo repite.
        await using var next = world.NewHost();
        await FlowRetirementWorld.RunAsync(next);
        await world.QuietAsync();
        Assert.Equal(asked ? 1 : 0, world.AskedFor(flow));
        Assert.Empty(world.Meta.Checks);

        await world.AdvanceAsync(TimeSpan.FromMinutes(6));
        await world.AssertRetiredOnceAsync(flow);
        Assert.Single(world.Meta.Checks);
    }

    [Fact]
    public async Task A_failure_while_reserving_is_the_last_thing_that_happens_and_the_queue_tries_again()
    {
        // La base falla al reservar el turno y después nadie más toca ese formulario ni esa organización.
        var cut = new CutBeforeCommit(context => context.ChangeTracker.Entries<WhatsAppFlowBinding>().Any(entry => entry.Entity.DeprecationInFlight));
        await using var world = await FlowRetirementWorld.StartAsync(configure: cut.Install);
        var organization = await world.OrganizationAsync();
        var form = Guid.CreateVersion7();
        var flow = await world.FlowAsync(organization, form);

        cut.Arm();
        await world.ChangeFormAsync(organization, form);
        Assert.True(await FlowRetirementWorld.TryUntilAsync(async () => await world.ScalarAsync<long>($"""
            SELECT count(*) FROM dispatch.dispatch_effects f JOIN dispatch.dispatch_events e USING (origin, effect_key, revision)
            WHERE e.contract = '{FlowRetirementWorld.Contract}' AND f.status = 'ready' AND f.attempts = 1 AND f.not_before > now()
            """) == 1), "The failed signal did not go back to the queue.");
        Assert.Empty(world.Meta.Deprecations);
        Assert.False((await world.ReadAsync(flow)).DeprecationInFlight);

        await world.AdvanceAsync(TimeSpan.FromSeconds(40));
        await world.AssertRetiredOnceAsync(flow);
    }

    [Fact]
    public async Task A_form_change_cut_while_marking_leaves_nothing_half_done_and_the_next_try_retires_it()
    {
        var cut = new CutBeforeCommit(context => context.ChangeTracker.Entries<WhatsAppFlowBinding>()
            .Any(entry => entry.Entity.DeprecationState == WhatsAppFlowDeprecationState.Pending));
        await using var world = await FlowRetirementWorld.StartAsync(transport: false, cut.Install);
        var organization = await world.OrganizationAsync();
        var form = Guid.CreateVersion7();
        var flow = await world.FlowAsync(organization, form);
        var change = new CheckWhatsAppFlowDeprecation(organization.Id, WhatsAppFlowDeprecationSignal.Form, form);

        cut.Arm();
        await Assert.ThrowsAsync<ExpectedCommitFailure>(() => FlowRetirementWorld.ConsumeAsync(world.Host, change));
        Assert.Null((await world.ReadAsync(flow)).DeprecationState);
        Assert.Empty(await world.SignalsAsync());

        // La marca y la señal que la sigue se confirman juntas.
        await FlowRetirementWorld.ConsumeAsync(world.Host, change);
        Assert.Equal(WhatsAppFlowDeprecationState.Pending, (await world.ReadAsync(flow)).DeprecationState);
        Assert.Equal(WhatsAppFlowDeprecationSignal.Due, Assert.Single(await world.SignalsAsync()).Message.Kind);
    }

    [Fact]
    public async Task Two_copies_retire_once_the_flows_of_two_organizations_even_if_every_signal_is_delivered_twice()
    {
        await using var world = await FlowRetirementWorld.StartAsync(transport: false);
        var flows = new List<WhatsAppFlowBinding>();
        foreach (var name in new[] { "Acme", "Otra" })
        {
            var organization = await world.OrganizationAsync(name);
            var form = Guid.CreateVersion7();
            flows.AddRange(await world.FlowsAsync(organization, form, 6));
            await world.ChangeFormAsync(organization, form);
            await world.ChangeFormAsync(organization, form);
        }

        // La copia que guardó los cambios se cayó antes de publicar: los toman dos que arrancan después.
        await using var first = world.NewHost();
        await using var second = world.NewHost();
        await Task.WhenAll(FlowRetirementWorld.RunAsync(first), FlowRetirementWorld.RunAsync(second));
        await world.AssertRetiredOnceAsync(flows);

        // Cada entrega vuelve, porque la copia se cortó antes de confirmársela a RabbitMQ.
        await world.ExecuteAsync($"""
            UPDATE dispatch.dispatch_effects f SET status = 'sending', resolved_at = NULL, attempt_token = gen_random_uuid(),
                lease_expires_at = now() - interval '1 minute'
            FROM dispatch.dispatch_events e WHERE e.contract = '{FlowRetirementWorld.Contract}' AND f.status = 'done'
              AND (e.origin, e.effect_key, e.revision) = (f.origin, f.effect_key, f.revision);
            UPDATE dispatch.dispatch_events SET published_at = NULL, published_by = NULL WHERE contract = '{FlowRetirementWorld.Contract}';
            SELECT pg_notify('dispatch_ready', '');
            """);
        await world.AssertRetiredOnceAsync(flows);
    }

    [Fact]
    public async Task What_the_lost_queue_and_the_previous_version_left_waiting_is_taken_up_when_a_copy_starts()
    {
        await using var world = await FlowRetirementWorld.StartAsync(transport: false);
        var organization = await world.OrganizationAsync();
        var form = Guid.CreateVersion7();
        // Con la cola perdida: marcado, y uno que esperaba a que venciera su envío.
        var marked = await world.FlowAsync(organization, form);
        var open = await world.FlowAsync(organization, form);
        var send = await world.SendAsync(organization, open, TimeSpan.FromHours(3));
        await FlowRetirementWorld.ConsumeAsync(world.Host, new(organization.Id, WhatsAppFlowDeprecationSignal.Form, form));
        await world.LoseQueuesAsync();

        // De la versión anterior, que no deja señales: uno vencido, uno que ya no se usa y no llegó a marcar, y uno en uso que venía difiriendo.
        var old = await world.OrganizationAsync("De antes");
        var oldForm = Guid.CreateVersion7();
        var expired = await world.FlowAsync(old, oldForm, prepare: binding => Assert.True(binding.MarkRetired(FlowRetirementWorld.UtcNow.AddMinutes(-20)).IsSuccess));
        var unmarked = await world.FlowAsync(old, oldForm, prepare: Deferred);
        var inUse = await world.FlowAsync(old, oldForm, retired: false, prepare: Deferred);
        // Y una con el módulo apagado, que espera a que lo prendan.
        var off = await world.OrganizationAsync("Apagada");
        var held = await world.FlowAsync(off, Guid.CreateVersion7(), prepare: Deferred);
        await WhatsAppAttentionJourney.DisableAsync(world.Host, off.Id, Ct);

        await using var first = world.NewHost();
        await using var second = world.NewHost();
        await Task.WhenAll(FlowRetirementWorld.RunAsync(first), FlowRetirementWorld.RunAsync(second));
        await world.QuietAsync();
        Assert.Empty(world.Meta.Deprecations);

        await Task.WhenAll(FlowRetirementWorld.RecoverAsync(first), FlowRetirementWorld.RecoverAsync(second));

        await world.AssertRetiredOnceAsync(marked, expired, unmarked);
        Assert.Equal(send.ExpiresAtUtc, Assert.NotNull((await world.ReadAsync(open)).DeprecationNextCheckAtUtc), TimeSpan.FromMilliseconds(1));
        var kept = await world.ReadAsync(inUse);
        Assert.Equal((null, null), (kept.DeprecationState, kept.DeprecationNextCheckAtUtc));
        Assert.Null((await world.ReadAsync(held)).DeprecationState);

        // Cada arranque agenda una sola vuelta más, para cuando ya no quede ninguna copia de la versión anterior.
        var later = (await world.SignalsAsync()).Where(signal => signal.Message.TenantId is null).ToArray();
        Assert.Equal(2, later.Length);
        Assert.All(later, signal => Assert.InRange(Assert.NotNull(signal.DeliveryAtUtc),
            FlowRetirementWorld.UtcNow.AddMinutes(55), FlowRetirementWorld.UtcNow.AddMinutes(61)));

        // Mientras se desplegaba, una copia vieja cerró otro turno sin dejar señal. Es lo único pendiente de su organización, que no tiene ninguna
        // propia: solo la puede encontrar la vuelta de una hora después.
        var deploying = await world.OrganizationAsync("Durante el despliegue");
        var late = await world.FlowAsync(deploying, Guid.CreateVersion7(), prepare: binding =>
        {
            Assert.True(binding.MarkRetired(FlowRetirementWorld.UtcNow).IsSuccess);
            Assert.True(binding.DeferDeprecationCheck(FlowRetirementWorld.UtcNow.AddMinutes(30), FlowRetirementWorld.UtcNow).IsSuccess);
        });
        Assert.DoesNotContain(await world.SignalsAsync(), signal => signal.Message.TenantId == deploying.Id);
        await world.AdvanceAsync(TimeSpan.FromMinutes(61));
        await world.AssertRetiredOnceAsync(late, marked, expired, unmarked);
        Assert.Equal(0, world.AskedFor(open));
        Assert.Equal(2L, await world.ScalarAsync<long>($"""
            SELECT count(*) FROM dispatch.dispatch_effects f JOIN dispatch.dispatch_events e USING (origin, effect_key, revision)
            WHERE e.contract = '{FlowRetirementWorld.Contract}' AND e.tenant_id IS NULL AND f.status = 'done'
            """));

        // El que esperaba a que venciera su envío también recuperó su señal.
        await world.AdvanceAsync(TimeSpan.FromHours(2));
        await world.AssertRetiredOnceAsync(open);
        Assert.Equal(0, world.AskedFor(inUse) + world.AskedFor(held));

        static void Deferred(WhatsAppFlowBinding binding) =>
            Assert.True(binding.DeferDeprecationCheck(FlowRetirementWorld.UtcNow.AddMinutes(10), FlowRetirementWorld.UtcNow).IsSuccess);
    }

    [Fact]
    public async Task Starting_a_copy_with_nothing_left_to_retire_only_schedules_the_look_after_the_deployment()
    {
        await using var world = await FlowRetirementWorld.StartAsync(transport: false);
        var organization = await world.OrganizationAsync();
        await world.FlowAsync(organization, Guid.CreateVersion7(), retired: false);

        await FlowRetirementWorld.RecoverAsync(world.Host);

        var signal = Assert.Single(await world.SignalsAsync());
        Assert.Equal(new CheckWhatsAppFlowDeprecation(null), signal.Message);
        Assert.InRange(Assert.NotNull(signal.DeliveryAtUtc), FlowRetirementWorld.UtcNow.AddMinutes(55), FlowRetirementWorld.UtcNow.AddMinutes(61));
    }

    [Fact]
    public async Task An_organization_is_reviewed_by_pages_and_each_one_leaves_what_it_still_has_to_do()
    {
        // La versión anterior dejó con fecha más de una página de versiones en uso. El que ya no se usa y el que espera a que venza su envío
        // están en la segunda.
        await using var world = await FlowRetirementWorld.StartAsync(transport: false);
        var organization = await world.OrganizationAsync();
        var form = Guid.CreateVersion7();
        var inUse = await world.FlowsAsync(organization, form, 205, retired: false, prepare: binding =>
            Assert.True(binding.DeferDeprecationCheck(FlowRetirementWorld.UtcNow.AddMinutes(10), FlowRetirementWorld.UtcNow).IsSuccess));
        var dueUtc = FlowRetirementWorld.UtcNow.AddHours(1);
        var waiting = await world.FlowAsync(organization, form, prepare: binding =>
        {
            Assert.True(binding.MarkRetired(FlowRetirementWorld.UtcNow).IsSuccess);
            Assert.True(binding.DeferDeprecationCheck(dueUtc, FlowRetirementWorld.UtcNow).IsSuccess);
        });
        var unused = await world.FlowAsync(organization, form);

        await FlowRetirementWorld.ConsumeAsync(world.Host, new(organization.Id));
        var next = Assert.Single(await world.SignalsAsync());
        Assert.Equal(new CheckWhatsAppFlowDeprecation(organization.Id, After: inUse.Select(flow => flow.Id).Order().ElementAt(199)), next.Message);
        Assert.Null(next.DeliveryAtUtc);
        Assert.Equal(5L, await DeferredAsync());

        await FlowRetirementWorld.ConsumeAsync(world.Host, next.Message);

        Assert.Equal(0L, await DeferredAsync());
        Assert.Equal(WhatsAppFlowDeprecationState.Pending, (await world.ReadAsync(unused)).DeprecationState);
        await world.AssertWaitsUntilAsync(waiting, dueUtc);
        Assert.Equal([WhatsAppFlowDeprecationSignal.Organization, WhatsAppFlowDeprecationSignal.Due, WhatsAppFlowDeprecationSignal.Due],
            (await world.SignalsAsync()).Select(signal => signal.Message.Kind).Order());

        Task<long> DeferredAsync() => world.ScalarAsync<long>("""
            SELECT count(*) FROM tenant."WhatsAppFlowBindings" WHERE "DeprecationState" IS NULL AND "DeprecationNextCheckAtUtc" IS NOT NULL
            """);
    }

    [Fact]
    public async Task Every_organization_with_something_left_gets_its_own_signal_by_pages()
    {
        await using var world = await FlowRetirementWorld.StartAsync(transport: false);
        var organizations = new List<Guid>();
        for (var index = 0; index < 3; index++)
        {
            var organization = await world.OrganizationAsync();
            await world.FlowAsync(organization, Guid.CreateVersion7(), prepare: binding => binding.MarkRetired(FlowRetirementWorld.UtcNow));
            organizations.Add(organization.Id);
        }

        await using var scope = world.Host.Services.CreateAsyncScope();
        var reader = scope.ServiceProvider.GetRequiredService<IWhatsAppFlowBindingReader>();
        var first = await reader.ListOrganizationsWithOpenDeprecationAsync(null, 2, Ct);
        var second = await reader.ListOrganizationsWithOpenDeprecationAsync(first[^1], 2, Ct);
        Assert.Equal((2, 1), (first.Count, second.Count));
        Assert.Equal(organizations.Order(), first.Concat(second).Order());

        await FlowRetirementWorld.ConsumeAsync(world.Host, new(null));

        Assert.Equal(organizations.Order(), (await world.SignalsAsync()).Select(signal => signal.Message.TenantId!.Value).Order());
        Assert.All(await world.SignalsAsync(), signal => Assert.Equal((WhatsAppFlowDeprecationSignal.Organization, null),
            (signal.Message.Kind, signal.DeliveryAtUtc)));
    }

    /// <summary>La copia se corta una vez, cuando va a buscar con qué token pedirle a Meta.</summary>
    private sealed class CutBeforeAsking : DbCommandInterceptor
    {
        private int _armed;

        public void Arm() => Interlocked.Exchange(ref _armed, 1);

        public void Install(IWebHostBuilder builder) => builder.ConfigureTestServices(services =>
            services.AddDbContext<ApplicationDbContext>(options => options.AddInterceptors(this)));

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData,
            InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default) =>
            command.CommandText.Contains("\"EncryptedToken\"", StringComparison.Ordinal) && Interlocked.Exchange(ref _armed, 0) == 1
                ? throw new ExpectedCommitFailure()
                : ValueTask.FromResult(result);
    }

    /// <summary>La copia se corta una vez, con lo suyo ya escrito y sin confirmar.</summary>
    private sealed class CutBeforeCommit(Func<DbContext, bool> cuts) : DbTransactionInterceptor
    {
        private int _armed;

        public void Arm() => Interlocked.Exchange(ref _armed, 1);

        public void Install(IWebHostBuilder builder) => builder.ConfigureTestServices(services =>
            services.AddDbContext<ApplicationDbContext>(options => options.AddInterceptors(this)));

        public override ValueTask<InterceptionResult> TransactionCommittingAsync(DbTransaction transaction, TransactionEventData eventData,
            InterceptionResult result, CancellationToken cancellationToken = default) =>
            eventData.Context is { } context && cuts(context) && Interlocked.Exchange(ref _armed, 0) == 1
                ? throw new ExpectedCommitFailure()
                : ValueTask.FromResult(result);
    }
}

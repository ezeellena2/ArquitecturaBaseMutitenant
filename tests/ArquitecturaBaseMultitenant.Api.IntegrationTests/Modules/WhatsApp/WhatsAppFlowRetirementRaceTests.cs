using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>
/// Los dos órdenes de guardado de cada cruce del retiro (trabajo 13). Una barrera frena al primero justo antes de confirmar hasta que el
/// segundo espera su bloqueo o termina; después una copia con RabbitMQ retoma lo que haya quedado. En los dos órdenes alguien lo despierta.
/// </summary>
public sealed class WhatsAppFlowRetirementRaceTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task When_the_reply_is_closed_first_the_look_that_finds_the_flow_taken_leaves_who_retries()
    {
        var closing = new CommitHold(context => context.ChangeTracker.Entries<WhatsAppMessage>().Any(entry => entry.Entity.ProcessedAtUtc is not null));
        await using var world = await FlowRetirementWorld.StartAsync(transport: false, closing.Install);
        var (organization, flow) = await WaitingForReplyAsync(world);
        var before = (await world.SignalsAsync()).Count;

        var (closed, looked) = await closing.RaceAsync(world.Host.Services, () => SettleAsync(world), () => LookAsync(world, organization), Ct);

        await closed;
        await looked;
        Assert.Empty(world.Meta.Deprecations);
        // La respuesta no esperó a nadie, y los dos dejaron quién lo mire.
        Assert.False(closing.SecondWaited);
        Assert.Equal(before + 2, (await world.SignalsAsync()).Count);
        await AssertTheNextCopyRetiresItAsync(world, flow);
    }

    [Fact]
    public async Task When_the_wait_is_recorded_first_the_reply_that_closes_later_sees_it_and_wakes_it()
    {
        var waiting = new CommitHold(context => context.ChangeTracker.Entries<WhatsAppFlowBinding>().Any());
        await using var world = await FlowRetirementWorld.StartAsync(transport: false, waiting.Install);
        var (organization, flow) = await WaitingForReplyAsync(world);
        var before = (await world.SignalsAsync()).Count;

        var (looked, closed) = await waiting.RaceAsync(world.Host.Services, () => LookAsync(world, organization), () => SettleAsync(world), Ct);

        await looked;
        await closed;
        // El que cierra la respuesta espera a que se registre la espera: si no, ninguno de los dos vería al otro.
        Assert.True(waiting.SecondWaited);
        Assert.Empty(world.Meta.Deprecations);
        Assert.Equal(before + 1, (await world.SignalsAsync()).Count);
        await AssertTheNextCopyRetiresItAsync(world, flow);
    }

    [Fact]
    public async Task When_the_last_two_replies_are_closed_at_once_only_the_second_wakes_it()
    {
        var closing = new CommitHold(context => context.ChangeTracker.Entries<WhatsAppMessage>().Any(entry => entry.Entity.ProcessedAtUtc is not null));
        await using var world = await FlowRetirementWorld.StartAsync(transport: false, closing.Install);
        var (organization, flow) = await WaitingForReplyAsync(world, replies: 2);
        var before = (await world.SignalsAsync()).Count;

        var (first, second) = await closing.RaceAsync(world.Host.Services, () => SettleAsync(world), () => SettleAsync(world), Ct);

        await first;
        await second;
        // Si no se esperaran, cada una vería abierta la otra y ninguna avisaría.
        Assert.True(closing.SecondWaited);
        Assert.Equal(before + 1, (await world.SignalsAsync()).Count);
        Assert.Equal(2, world.Records.Saved.Distinct(StringComparer.Ordinal).Count());
        await AssertTheNextCopyRetiresItAsync(world, flow);
    }

    [Fact]
    public async Task A_version_marked_and_looked_at_while_its_reply_is_being_closed_is_not_left_waiting_for_nobody()
    {
        // El que cierra la respuesta ya vio el vínculo sin marcar. Mientras confirma, lo marcan y lo miran: la respuesta todavía parece en la
        // cola, así que nadie agenda nada. Sin tomar el vínculo antes de mirarlo, ese retiro se pierde.
        var closing = new CommitHold(context => context.ChangeTracker.Entries<WhatsAppMessage>().Any(entry => entry.Entity.ProcessedAtUtc is not null));
        await using var world = await FlowRetirementWorld.StartAsync(transport: false, closing.Install);
        var organization = await world.OrganizationAsync();
        var form = Guid.CreateVersion7();
        var flow = await world.FlowAsync(organization, form);
        await world.ReplyAsync(organization, await world.SendAsync(organization, flow, TimeSpan.FromMinutes(1)));
        await world.AdvanceAsync(TimeSpan.FromMinutes(2));

        var (closed, marked) = await closing.RaceAsync(world.Host.Services, () => SettleAsync(world), () => DoneAsync(MarkAndLookAsync()), Ct);

        await closed;
        await marked;
        Assert.Empty(world.Meta.Deprecations);
        await using var next = world.NewHost();
        await FlowRetirementWorld.RunAsync(next);
        await world.AdvanceAsync(TimeSpan.FromSeconds(31));
        await world.AssertRetiredOnceAsync(flow);

        async Task MarkAndLookAsync()
        {
            await FlowRetirementWorld.ConsumeAsync(world.Host, new(organization.Id, WhatsAppFlowDeprecationSignal.Form, form));
            foreach (var signal in (await world.SignalsAsync()).Where(signal => signal.DeliveryAtUtc is null))
                await FlowRetirementWorld.ConsumeAsync(world.Host, signal.Message);
            await world.ExecuteAsync($"DELETE FROM dispatch.dispatch_events WHERE contract = '{FlowRetirementWorld.Contract}' AND delivery_at IS NULL");
        }
    }

    [Fact]
    public async Task A_reply_closed_while_its_version_is_being_marked_waits_for_the_mark_and_wakes_it()
    {
        // La respuesta retiene un vínculo que todavía no estaba marcado: también hay que tomarlo, o la marca que se está guardando no lo ve.
        var marking = new CommitHold(context => context.ChangeTracker.Entries<WhatsAppFlowBinding>()
            .Any(entry => entry.Entity.DeprecationState == WhatsAppFlowDeprecationState.Pending));
        await using var world = await FlowRetirementWorld.StartAsync(transport: false, marking.Install);
        var organization = await world.OrganizationAsync();
        var form = Guid.CreateVersion7();
        var flow = await world.FlowAsync(organization, form);
        await world.ReplyAsync(organization, await world.SendAsync(organization, flow, TimeSpan.FromMinutes(1)));
        await world.AdvanceAsync(TimeSpan.FromMinutes(2));

        var (marked, closed) = await marking.RaceAsync(world.Host.Services,
            () => DoneAsync(FlowRetirementWorld.ConsumeAsync(world.Host, new(organization.Id, WhatsAppFlowDeprecationSignal.Form, form))),
            () => SettleAsync(world), Ct);

        await marked;
        await closed;
        Assert.True(marking.SecondWaited);
        Assert.Equal(2, (await world.SignalsAsync()).Count);
        await AssertTheNextCopyRetiresItAsync(world, flow);
    }

    [Fact]
    public async Task A_send_being_saved_when_its_version_is_retired_is_never_cut_short()
    {
        var sending = new CommitHold(context => context.ChangeTracker.Entries<WhatsAppFlowSession>().Any());
        await using var world = await FlowRetirementWorld.StartAsync(transport: false, sending.Install);
        var organization = await world.OrganizationAsync();
        var form = Guid.CreateVersion7();
        var flow = await world.FlowAsync(organization, form);
        var expiresAtUtc = FlowRetirementWorld.UtcNow.AddHours(1);

        var (sent, marked) = await sending.RaceAsync(world.Host.Services, () => DoneAsync(SendAsync(world, organization, flow, expiresAtUtc)),
            () => DoneAsync(FlowRetirementWorld.ConsumeAsync(world.Host, new(organization.Id, WhatsAppFlowDeprecationSignal.Form, form))), Ct);

        await sent;
        await marked;
        // El envío tenía tomado el vínculo: no se marcó, y la señal vuelve en unos segundos.
        Assert.Null((await world.ReadAsync(flow)).DeprecationState);
        await using var next = world.NewHost();
        await FlowRetirementWorld.RunAsync(next);
        await world.AdvanceAsync(TimeSpan.FromSeconds(31));
        expiresAtUtc = expiresAtUtc.AddSeconds(-31);
        await world.AssertWaitsUntilAsync(flow, expiresAtUtc);
        Assert.Empty(world.Meta.Deprecations);

        await world.AdvanceAsync(TimeSpan.FromMinutes(61));
        await world.AssertRetiredOnceAsync(flow);
    }

    [Fact]
    public async Task Two_copies_looking_at_the_same_time_ask_meta_once()
    {
        var reserving = new CommitHold(context => context.ChangeTracker.Entries<WhatsAppFlowBinding>().Any(entry => entry.Entity.DeprecationInFlight));
        await using var world = await FlowRetirementWorld.StartAsync(transport: false, reserving.Install);
        var organization = await world.OrganizationAsync();
        var form = Guid.CreateVersion7();
        var flow = await world.FlowAsync(organization, form);
        await FlowRetirementWorld.ConsumeAsync(world.Host, new(organization.Id, WhatsAppFlowDeprecationSignal.Form, form));

        var (first, second) = await reserving.RaceAsync(world.Host.Services, () => LookAsync(world, organization), () => LookAsync(world, organization), Ct);

        await first;
        await second;
        Assert.Equal(1, world.AskedFor(flow));
        Assert.Equal(WhatsAppFlowDeprecationState.Deprecated, (await world.ReadAsync(flow)).DeprecationState);
    }

    /// <summary>Un Flow marcado cuyos envíos vencieron, con la respuesta de cada uno todavía en la cola de entrada.</summary>
    private static async Task<(FlowRetirementWorld.ConnectedOrganization Organization, WhatsAppFlowBinding Flow)> WaitingForReplyAsync(
        FlowRetirementWorld world, int replies = 1)
    {
        var organization = await world.OrganizationAsync();
        var form = Guid.CreateVersion7();
        var flow = await world.FlowAsync(organization, form);
        var last = DateTime.MinValue;
        for (var reply = 0; reply < replies; reply++)
        {
            var send = await world.SendAsync(organization, flow, TimeSpan.FromHours(1));
            await world.ReplyAsync(organization, send);
            last = send.ExpiresAtUtc;
        }

        await FlowRetirementWorld.ConsumeAsync(world.Host, new(organization.Id, WhatsAppFlowDeprecationSignal.Form, form));
        await FlowRetirementWorld.ConsumeAsync(world.Host, new(organization.Id, WhatsAppFlowDeprecationSignal.Due));
        await world.AssertWaitsUntilAsync(flow, last);
        await world.AdvanceAsync(TimeSpan.FromMinutes(61));
        return (organization, flow);
    }

    private static async Task AssertTheNextCopyRetiresItAsync(FlowRetirementWorld world, WhatsAppFlowBinding flow)
    {
        // Las señales que quedaron son las de verdad: las publica y consume otra copia por RabbitMQ.
        await using var next = world.NewHost();
        await FlowRetirementWorld.RunAsync(next);
        await world.AssertRetiredOnceAsync(flow);
    }

    private static Task<bool> LookAsync(FlowRetirementWorld world, FlowRetirementWorld.ConnectedOrganization organization) =>
        DoneAsync(FlowRetirementWorld.ConsumeAsync(world.Host, new(organization.Id, WhatsAppFlowDeprecationSignal.Due)));

    private static Task<bool> SettleAsync(FlowRetirementWorld world) => DoneAsync(WhatsAppAttentionJourney.ProcessInboundAsync(world.Host, Ct));

    /// <summary>Lo que hace un envío: toma el vínculo publicado y guarda su sesión en la misma transacción.</summary>
    private static Task SendAsync(FlowRetirementWorld world, FlowRetirementWorld.ConnectedOrganization organization, WhatsAppFlowBinding flow, DateTime expiresAtUtc) =>
        world.SaveAsync(organization.Id, async (services, ct) =>
        {
            Assert.NotNull(await services.GetRequiredService<IWhatsAppFlowBindingReader>().FindPublishedAsync(flow.VersionId, flow.WabaId, ct));
            services.GetRequiredService<ApplicationDbContext>().AddRange(FlowRetirementWorld.NewSend(services, organization, flow, expiresAtUtc).Rows);
        });

    private static async Task<bool> DoneAsync(Task work)
    {
        await work;
        return true;
    }
}

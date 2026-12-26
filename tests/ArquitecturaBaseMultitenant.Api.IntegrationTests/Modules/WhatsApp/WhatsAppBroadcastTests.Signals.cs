using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>
/// Trabajo 12: cada espera de una difusión termina con el aviso de lo que la suelta. En ninguna de estas pruebas hay algo que recorra las
/// difusiones: si falta un aviso, la difusión se queda quieta y la prueba falla.
/// </summary>
public sealed partial class WhatsAppBroadcastTests
{
    /// <summary>
    /// Mientras Plataforma tiene suspendida a la organización no sale nada, tampoco lo que ya estaba en la cola. Al reactivarla sigue sola, una
    /// vez por persona, y lo que venció mientras tanto queda en pausa para que alguien decida.
    /// </summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task A_suspended_organization_sends_nothing_and_its_broadcasts_continue_when_it_is_back(bool queued, bool expires)
    {
        await using var app = await QuotaHost.StartAsync(limit: 100);
        var (tenantId, _) = await app.OrganizationAsync();
        var (neighborId, _) = await app.OrganizationAsync();
        var broadcast = await app.AddAsync(tenantId, contacts: 2);
        if (queued) await app.SignalsAsync();

        await app.ChangeOrganizationAsync(tenantId, organization => organization.Suspend());
        var neighbor = await app.AddAsync(neighborId, contacts: 1);
        await app.AdvanceAsync(TimeSpan.FromMinutes(5));
        Assert.Equal((queued ? WhatsAppBroadcastStatus.Sending : WhatsAppBroadcastStatus.Scheduled, null, "Pending, Pending"),
            await app.StateAsync(tenantId, broadcast));
        Assert.Equal((WhatsAppBroadcastStatus.Sent, null, "Sent"), await app.StateAsync(neighborId, neighbor));
        Assert.Equal(1, app.Meta.Total);

        await app.AdvanceAsync(expires ? TimeSpan.FromHours(25) : TimeSpan.FromHours(2));
        await app.ChangeOrganizationAsync(tenantId, organization => organization.Activate());
        await app.AdvanceAsync(TimeSpan.FromMinutes(1));
        Assert.Equal(expires
                ? (WhatsAppBroadcastStatus.Paused, WhatsAppBroadcastPauseReason.WindowExpired, "Pending, Pending")
                : (WhatsAppBroadcastStatus.Sent, null, "Sent, Sent"),
            await app.StateAsync(tenantId, broadcast));
        Assert.Equal(expires ? 1 : 3, app.Meta.Total);
    }

    public enum Blockage { Restricted, WithoutPayment, TokenRejected }

    /// <summary>
    /// Una difusión que espera el cupo no manda nada, así que ningún envío descubre que su número dejó de servir: lo avisa Meta, y queda en
    /// pausa en ese momento y no cuando se libere un lugar.
    /// </summary>
    [Theory]
    [InlineData(Blockage.Restricted, WhatsAppBroadcastPauseReason.ChannelRestricted)]
    [InlineData(Blockage.WithoutPayment, WhatsAppBroadcastPauseReason.ChannelPaymentMissing)]
    [InlineData(Blockage.TokenRejected, WhatsAppBroadcastPauseReason.ChannelReconnectRequired)]
    public async Task A_number_that_meta_blocks_pauses_the_broadcast_that_only_waits_for_the_daily_limit(Blockage blockage,
        WhatsAppBroadcastPauseReason reason)
    {
        await using var app = await QuotaHost.StartAsync(limit: 1);
        var (tenantId, number) = await app.OrganizationAsync();
        var broadcast = await app.AddAsync(tenantId, contacts: 2);
        await app.AdvanceAsync(TimeSpan.FromMinutes(1));
        Assert.Equal((WhatsAppBroadcastStatus.Sending, null, "Pending, Sent"), await app.StateAsync(tenantId, broadcast));

        await app.OnPlatformAsync(async (services, ct) =>
        {
            var numbers = services.GetRequiredService<WhatsAppChannelUsageWriter>();
            var nowUtc = app.Clock.GetUtcNow().UtcDateTime;
            if (blockage == Blockage.Restricted)
                await numbers.ApplyAccountAndQualityUpdatesAsync([new WhatsAppWebhookAccountUpdate(await QuotaHost.AccountAsync(services, number),
                    WhatsAppWebhookAccountEvent.RestrictionApplied, RestrictionUntilUtc: nowUtc.AddDays(3), OccurredAtUtc: nowUtc)], [], ct);
            else if (blockage == Blockage.WithoutPayment) Assert.NotNull(await numbers.MarkPaymentMissingAsync(number, ct));
            else Assert.NotNull(await numbers.MarkReconnectRequiredAsync(number, ct));
        });
        await app.SignalsAsync();

        Assert.Equal((WhatsAppBroadcastStatus.Paused, reason, "Pending, Sent"), await app.StateAsync(tenantId, broadcast));
    }

    public enum PersonChange { DisconnectsTheNumber, ChecksANumberWithoutPayment, DeletesTheTemplate }

    /// <summary>
    /// Lo que alguien de la organización cambia mientras una difusión solo espera el cupo se nota en el momento: sin número o sin medio de pago
    /// queda en pausa, y sin su plantilla termina con los que faltan como no enviados.
    /// </summary>
    [Theory]
    [InlineData(PersonChange.DisconnectsTheNumber, WhatsAppBroadcastStatus.Paused, WhatsAppBroadcastPauseReason.ChannelUnavailable, "Pending, Sent")]
    [InlineData(PersonChange.ChecksANumberWithoutPayment, WhatsAppBroadcastStatus.Paused, WhatsAppBroadcastPauseReason.ChannelPaymentMissing, "Pending, Sent")]
    [InlineData(PersonChange.DeletesTheTemplate, WhatsAppBroadcastStatus.Sent, null, "Failed, Sent")]
    public async Task What_a_person_changes_reaches_at_once_the_broadcast_that_only_waits_for_the_daily_limit(PersonChange change,
        WhatsAppBroadcastStatus status, WhatsAppBroadcastPauseReason? reason, string recipients)
    {
        await using var app = await QuotaHost.StartAsync(() => 1, builder => builder.ConfigureTestServices(services =>
            services.Replace(ServiceDescriptor.Singleton<IWhatsAppGraphClient>(new FakeGraph { HasPayment = false, Token = "token-fixture" }))));
        var (tenantId, _) = await app.OrganizationAsync();
        var broadcast = await app.AddAsync(tenantId, contacts: 2);
        await app.AdvanceAsync(TimeSpan.FromMinutes(1));
        Assert.Equal((WhatsAppBroadcastStatus.Sending, null, "Pending, Sent"), await app.StateAsync(tenantId, broadcast));

        await app.AsPersonAsync(tenantId, async (services, ct) =>
        {
            var db = services.GetRequiredService<ApplicationDbContext>();
            if (change == PersonChange.DeletesTheTemplate)
            {
                var template = await db.Set<WhatsAppTemplate>().AsNoTracking().SingleAsync(ct);
                return (await services.GetRequiredService<IWhatsAppTemplateService>().DeleteAsync(template.Id, new(template.Version), ct)).IsSuccess;
            }
            var number = await db.Set<WhatsAppChannel>().AsNoTracking().SingleAsync(channel => channel.OrganizationId == tenantId, ct);
            var numbers = services.GetRequiredService<IWhatsAppNumberService>();
            return change == PersonChange.DisconnectsTheNumber
                ? (await numbers.DisconnectAsync(number.Id, new(number.Version), ct)).IsSuccess
                : (await numbers.CheckAsync(number.Id, new(number.Version), ct)).IsSuccess;
        });
        await app.SignalsAsync();

        Assert.Equal((status, reason, recipients), await app.StateAsync(tenantId, broadcast));
    }

    /// <summary>Meta le sube el tope al número con la difusión esperando: el resto sale en el momento, sin esperar la hora ni el día siguiente.</summary>
    [Fact]
    public async Task A_higher_limit_announced_by_meta_releases_the_broadcast_at_once()
    {
        var limit = 1;
        await using var app = await QuotaHost.StartAsync(() => limit);
        var (tenantId, number) = await app.OrganizationAsync();
        var broadcast = await app.AddAsync(tenantId, contacts: 3);
        await app.AdvanceAsync(TimeSpan.FromMinutes(1));
        Assert.Equal((WhatsAppBroadcastStatus.Sending, null, "Pending, Pending, Sent"), await app.StateAsync(tenantId, broadcast));

        limit = 100;
        await app.OnPlatformAsync(async (services, ct) => await services.GetRequiredService<WhatsAppChannelUsageWriter>()
            .ApplyAccountAndQualityUpdatesAsync([], [new WhatsAppWebhookQualityUpdate(await QuotaHost.AccountAsync(services, number), number, null, null, null,
                app.Clock.GetUtcNow().UtcDateTime)], ct));
        await app.AdvanceAsync(TimeSpan.FromMinutes(1));

        Assert.Equal((WhatsAppBroadcastStatus.Sent, null, "Sent, Sent, Sent"), await app.StateAsync(tenantId, broadcast));
    }

    /// <summary>Meta rechaza la plantilla de una difusión que espera el cupo: los que faltan figuran como no enviados, con el motivo, y termina.</summary>
    [Fact]
    public async Task A_template_that_stops_working_closes_the_broadcast_that_only_waits_for_the_daily_limit()
    {
        await using var app = await QuotaHost.StartAsync(limit: 1);
        var (tenantId, number) = await app.OrganizationAsync();
        var broadcast = await app.AddAsync(tenantId, contacts: 2);
        await app.AdvanceAsync(TimeSpan.FromMinutes(1));

        await app.OnPlatformAsync(async (services, ct) =>
        {
            var account = await QuotaHost.AccountAsync(services, number);
            var state = await services.GetRequiredService<ApplicationDbContext>().Set<WhatsAppTemplateState>().AsNoTracking()
                .SingleAsync(value => value.WabaId == account, ct);
            await services.GetRequiredService<WhatsAppTemplateStateWriter>().ApplyAsync(account, [new WhatsAppMetaTemplate(state.MetaTemplateId,
                state.MetaName, state.MetaLanguage, WhatsAppTemplateStatus.Rejected, null, "ABUSIVE_CONTENT")
            { OccurredAtUtc = app.Clock.GetUtcNow().UtcDateTime }], null, ct);
        });
        await app.SignalsAsync();

        Assert.Equal((WhatsAppBroadcastStatus.Sent, null, "Failed, Sent"), await app.StateAsync(tenantId, broadcast));
        Assert.Equal(1, app.Meta.Total);
    }

    /// <summary>
    /// Mientras Meta no dice el tope, se lo vuelve a preguntar cada cinco minutos, y a la tercera vez seguida la difusión queda en pausa. La
    /// cuenta va con el aviso: vale aunque cada vez conteste otra copia, y una respuesta en el medio la vuelve a cero.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Meta_without_a_limit_is_asked_three_times_five_minutes_apart_whichever_copy_asks(bool answersInTheMiddle)
    {
        await using var app = await QuotaHost.StartAsync(limit: 1);
        var (tenantId, number) = await app.OrganizationAsync();
        app.Limits.Failure = WhatsAppErrors.NumberMetaRejected("100");
        var broadcast = await app.AddAsync(tenantId, contacts: 2);
        await app.AdvanceAsync(TimeSpan.FromMinutes(5) + TimeSpan.FromSeconds(10));
        Assert.Equal([number, number], app.Limits.Asked);
        Assert.Equal((WhatsAppBroadcastStatus.Scheduled, null, "Pending, Pending"), await app.StateAsync(tenantId, broadcast));

        // La tercera la hace una copia que arrancó recién: no recuerda nada.
        await using var copy = app.Host.WithWebHostBuilder(_ => { });
        var retry = Assert.Single(app.Signals.Pending, signal => signal.Message is TriggerWhatsAppBroadcast { Closing: false });
        Assert.Equal(app.Clock.GetUtcNow() + TimeSpan.FromMinutes(5), retry.DueAt, TimeSpan.FromSeconds(15));
        if (answersInTheMiddle) app.Limits.Failure = null;
        await SignalQueue.ConsumeAsync(copy, retry.Message, Ct);

        // Si contesta, sale uno y vuelve a preguntar para saber si entra otro.
        Assert.Equal(answersInTheMiddle ? 4 : 3, app.Limits.Asked.Count);
        Assert.Equal(answersInTheMiddle
                ? (WhatsAppBroadcastStatus.Sending, null, "Pending, Queued")
                : (WhatsAppBroadcastStatus.Paused, WhatsAppBroadcastPauseReason.ChannelUnavailable, "Pending, Pending"),
            await app.StateAsync(tenantId, broadcast));
    }

    /// <summary>
    /// Diez difusiones que esperan el mismo lugar comparten la revisión de su organización, para la hora en que se libera el primero. Al liberarse
    /// salen en orden, la que más espera primero, y lo que quedó de más en la cola no manda nada.
    /// </summary>
    [Fact]
    public async Task Every_broadcast_that_waits_for_the_daily_limit_shares_one_signal_and_the_oldest_goes_first()
    {
        await using var app = await QuotaHost.StartAsync(limit: 1);
        var (tenantId, _) = await app.OrganizationAsync();
        await app.AddAsync(tenantId, contacts: 1, TimeSpan.FromHours(1));
        await app.AdvanceAsync(TimeSpan.FromHours(23) + TimeSpan.FromMinutes(30));
        var waiting = new List<Guid>();
        for (var index = 0; index < 10; index++)
        {
            waiting.Add(await app.AddAsync(tenantId, contacts: 1));
            await app.AdvanceAsync(TimeSpan.FromSeconds(1));
        }

        // Falta media hora para que se libere el lugar de ayer, redondeada a cinco minutos.
        Assert.InRange((await app.ReviewAsync(tenantId)).DueAt - app.Clock.GetUtcNow(), TimeSpan.FromMinutes(29), TimeSpan.FromMinutes(36));
        await app.AdvanceAsync(TimeSpan.FromMinutes(40));

        Assert.Equal((WhatsAppBroadcastStatus.Sent, null, "Sent"), await app.StateAsync(tenantId, waiting[0]));
        foreach (var later in waiting.Skip(1))
            Assert.Equal((WhatsAppBroadcastStatus.Scheduled, null, "Pending"), await app.StateAsync(tenantId, later));
        Assert.Equal((await app.ReviewAsync(tenantId)).Message, Assert.Single(app.Signals.Pending, pending => pending.Message is CheckWhatsAppBroadcasts).Message);
        Assert.Equal(2, app.Meta.Total);
    }

    /// <summary>
    /// La revisión que esperaba el cupo queda reemplazada por la de un cambio: llega a su hora y no empieza. La vigente suelta su marca al
    /// empezar, así lo que cambie mientras trabaja deja otra, y entregada de nuevo tampoco se pierde.
    /// </summary>
    [Fact]
    public async Task Only_the_earliest_review_of_an_organization_starts_and_from_then_on_a_change_leaves_another()
    {
        await using var app = await QuotaHost.StartAsync(limit: 1);
        var (tenantId, _) = await app.OrganizationAsync();
        await app.AddAsync(tenantId, contacts: 2);
        await app.AdvanceAsync(TimeSpan.FromMinutes(1));
        var waiting = (CheckWhatsAppBroadcasts)(await app.ReviewAsync(tenantId)).Message;

        await using var scope = app.Host.Services.CreateAsyncScope();
        using var entered = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        var dispatch = scope.ServiceProvider.GetRequiredService<IWhatsAppBroadcastDispatchService>();
        Assert.True((await dispatch.RequestReviewAsync(rearm: false, Ct)).IsSuccess);
        var current = (CheckWhatsAppBroadcasts)(await app.ReviewAsync(tenantId)).Message;
        Assert.NotEqual(waiting, current);

        Assert.False((await dispatch.StartReviewAsync(waiting, Ct)).Value);
        Assert.True((await dispatch.StartReviewAsync(current, Ct)).Value);
        Assert.True((await dispatch.StartReviewAsync(current, Ct)).Value);
        Assert.True((await dispatch.RequestReviewAsync(rearm: false, Ct)).IsSuccess);
        Assert.NotEqual(current, (await app.ReviewAsync(tenantId)).Message);
        Assert.False((await dispatch.StartReviewAsync(current, Ct)).Value);
    }

    /// <summary>
    /// Se libera un lugar y, mientras se le pregunta el tope a Meta por la que más espera, otra copia la pausa. El aviso de esa hora era el único
    /// que quedaba: sigue con la que le sigue en vez de darse por terminado.
    /// </summary>
    [Fact]
    public async Task A_broadcast_paused_while_meta_is_asked_does_not_leave_the_next_one_waiting()
    {
        await using var app = await QuotaHost.StartAsync(limit: 1);
        var (tenantId, _) = await app.OrganizationAsync();
        await app.AddAsync(tenantId, contacts: 1, TimeSpan.FromHours(1));
        await app.AdvanceAsync(TimeSpan.FromHours(23) + TimeSpan.FromMinutes(30));
        var oldest = await app.AddAsync(tenantId, contacts: 1);
        await app.AdvanceAsync(TimeSpan.FromSeconds(1));
        var next = await app.AddAsync(tenantId, contacts: 1);
        await app.AdvanceAsync(TimeSpan.FromSeconds(1));
        Assert.Equal(1, app.Meta.Total);

        app.Limits.Meanwhile = () => PauseAsync(app.Host, tenantId, oldest);
        await app.AdvanceAsync(TimeSpan.FromMinutes(40));

        Assert.Equal((WhatsAppBroadcastStatus.Paused, WhatsAppBroadcastPauseReason.ChannelReconnectRequired, "Pending"),
            await app.StateAsync(tenantId, oldest));
        Assert.Equal((WhatsAppBroadcastStatus.Sent, null, "Sent"), await app.StateAsync(tenantId, next));
        Assert.Equal(2, app.Meta.Total);
    }

    /// <summary>
    /// Termina el plazo de una difusión que todavía tenía a los suyos en la cola: los lugares que deja son de la que espera el cupo, que sale en
    /// el momento y no cuando se le vuelva a preguntar el tope a Meta.
    /// </summary>
    [Fact]
    public async Task The_close_of_a_broadcast_gives_its_places_to_the_one_that_waits()
    {
        await using var app = await QuotaHost.StartAsync(limit: 2);
        var (tenantId, _) = await app.OrganizationAsync();
        var closing = await app.AddAsync(tenantId, contacts: 2, TimeSpan.FromMinutes(30));
        await app.SignalsAsync();
        app.Clock.Advance(TimeSpan.FromSeconds(1));
        var waiting = await app.AddAsync(tenantId, contacts: 2);
        await app.Signals.AdvanceAsync(app.Host, app.Clock, TimeSpan.FromMinutes(29), Ct);
        Assert.Equal((WhatsAppBroadcastStatus.Sending, null, "Queued, Queued"), await app.StateAsync(tenantId, closing));
        Assert.Equal((WhatsAppBroadcastStatus.Scheduled, null, "Pending, Pending"), await app.StateAsync(tenantId, waiting));

        await app.Signals.AdvanceAsync(app.Host, app.Clock, TimeSpan.FromMinutes(2), Ct);
        Assert.Equal((WhatsAppBroadcastStatus.Paused, WhatsAppBroadcastPauseReason.WindowExpired, "Pending, Pending"),
            await app.StateAsync(tenantId, closing));
        await app.DeliverAsync();
        Assert.Equal((WhatsAppBroadcastStatus.Sent, null, "Sent, Sent"), await app.StateAsync(tenantId, waiting));
        Assert.Equal(2, app.Meta.Total);
    }

    /// <summary>
    /// Se pierde RabbitMQ con su cola, o una copia de la versión anterior dejó difusiones sin aviso: al arrancar se retoma lo que ya toca, lo
    /// que espera el cupo y lo programado para dentro de semanas, cada cosa a su hora y una sola vez, aunque se arranque dos veces.
    /// </summary>
    [Fact]
    public async Task Losing_the_queue_loses_no_broadcast_not_even_one_scheduled_for_weeks_later()
    {
        await using var app = await QuotaHost.StartAsync(limit: 2);
        app.Validity.Broadcasts = TimeSpan.FromHours(72);
        var (waitingId, _) = await app.OrganizationAsync();
        var waiting = await app.AddAsync(waitingId, contacts: 3, TimeSpan.FromDays(2));
        await app.AdvanceAsync(TimeSpan.FromMinutes(1));
        var (scheduledId, _) = await app.OrganizationAsync();
        var scheduled = await app.AddAsync(scheduledId, contacts: 1, startsIn: TimeSpan.FromDays(20));
        var (dueId, _) = await app.OrganizationAsync();
        var due = await app.AddAsync(dueId, contacts: 1);
        // En pausa también tiene plazo: al terminar se puede reprogramar.
        var (stoppedId, _) = await app.OrganizationAsync();
        var stopped = await app.AddAsync(stoppedId, contacts: 1, TimeSpan.FromHours(20));
        await PauseAsync(app.Host, stoppedId, stopped);
        var (idleId, _) = await app.OrganizationAsync();

        app.Signals.Lose();
        await app.AdvanceAsync(TimeSpan.FromHours(2));
        Assert.Equal((WhatsAppBroadcastStatus.Scheduled, null, "Pending"), await app.StateAsync(dueId, due));

        await app.RecoverAsync();
        await app.RecoverAsync();
        Assert.Equal((WhatsAppBroadcastStatus.Sent, null, "Sent"), await app.StateAsync(dueId, due));
        Assert.DoesNotContain(app.Signals.Pending, signal => signal.Message.ToString()!.Contains(idleId.ToString(), StringComparison.Ordinal));
        await app.AdvanceAsync(TimeSpan.FromDays(1));
        Assert.Equal((WhatsAppBroadcastStatus.Sent, null, "Sent, Sent, Sent"), await app.StateAsync(waitingId, waiting));
        Assert.Equal((WhatsAppBroadcastStatus.Paused, WhatsAppBroadcastPauseReason.WindowExpired, "Pending"), await app.StateAsync(stoppedId, stopped));
        Assert.Equal((WhatsAppBroadcastStatus.Scheduled, null, "Pending"), await app.StateAsync(scheduledId, scheduled));
        await app.AdvanceAsync(TimeSpan.FromDays(19));
        Assert.Equal((WhatsAppBroadcastStatus.Sent, null, "Sent"), await app.StateAsync(scheduledId, scheduled));
        Assert.Equal((5, 5), (app.Meta.Total, app.Meta.People));
    }

    /// <summary>El reloj de la copia que atiende va atrasado: el inicio llega antes de hora, vuelve a esperar la suya y no se pierde.</summary>
    [Fact]
    public async Task A_start_that_arrives_before_its_time_waits_again_instead_of_being_lost()
    {
        await using var app = await QuotaHost.StartAsync(limit: 10);
        var (tenantId, _) = await app.OrganizationAsync();
        var broadcast = await app.AddAsync(tenantId, contacts: 1, startsIn: TimeSpan.FromHours(1));
        var start = Assert.Single(app.Signals.Pending, signal => signal.Message is TriggerWhatsAppBroadcast { Closing: false });
        app.Signals.Lose(message => ReferenceEquals(message, start.Message));
        app.Clock.Advance(TimeSpan.FromMinutes(59));

        await SignalQueue.ConsumeAsync(app.Host, start.Message, Ct);
        Assert.Equal((WhatsAppBroadcastStatus.Scheduled, null, "Pending"), await app.StateAsync(tenantId, broadcast));
        await app.AdvanceAsync(TimeSpan.FromMinutes(2));
        Assert.Equal((WhatsAppBroadcastStatus.Sent, null, "Sent"), await app.StateAsync(tenantId, broadcast));
        Assert.Equal(1, app.Meta.Total);
    }

    /// <summary>
    /// Una difusión decide que no hay lugar en el mismo momento en que otra persona devuelve el suyo. No importa quién confirma primero: el
    /// aviso para dentro de unos segundos queda, y la que espera entra.
    /// </summary>
    [Fact]
    public async Task A_place_returned_while_another_broadcast_decides_to_wait_is_not_missed()
    {
        var (waiting, commits) = (Guid.Empty, 0);
        // El primer commit con la que espera es el que mira si tiene algo que sacar de la cola; el segundo, el que decide esperar.
        var hold = new CommitHold(context => waiting != Guid.Empty
            && context.ChangeTracker.Entries<WhatsAppBroadcast>().Any(entry => entry.Entity.Id == waiting) && ++commits == 2);
        await using var app = await QuotaHost.StartAsync(() => 1, hold.Install);
        var (tenantId, _) = await app.OrganizationAsync();
        var full = await app.AddAsync(tenantId, contacts: 1);
        await app.SignalsAsync();
        await app.WithdrawConsentAsync(tenantId, (await app.QueuedRecipientAsync(tenantId, full)).CustomerId);
        app.Clock.Advance(TimeSpan.FromSeconds(1));
        var next = await app.AddAsync(tenantId, contacts: 1);
        waiting = next;

        async Task<bool> DecideAsync()
        {
            await app.SignalsAsync();
            return true;
        }

        async Task<bool> ReturnPlaceAsync()
        {
            await app.DeliverAsync();
            return true;
        }

        var (first, second) = await hold.RaceAsync(app.Host.Services, DecideAsync, ReturnPlaceAsync, Ct);
        Assert.Equal((true, true), (await first, await second));
        Assert.True(hold.SecondWaited);
        Assert.Equal((WhatsAppBroadcastStatus.Scheduled, null, "Pending"), await app.StateAsync(tenantId, next));
        await app.AdvanceAsync(TimeSpan.FromMinutes(1));
        Assert.Equal((WhatsAppBroadcastStatus.Sent, null, "Sent"), await app.StateAsync(tenantId, next));
        Assert.Equal(1, app.Meta.Total);
    }

    /// <summary>
    /// J12.5: mil personas con quinientos lugares por día, otra difusión más nueva que compite por ellos, una vecina con lugar y dos copias que
    /// atienden cada aviso a la vez. Al segundo día están todas, una vez cada una, y Meta no recibió ninguna de más.
    /// </summary>
    [Fact]
    public async Task A_thousand_people_with_five_hundred_places_a_day_get_it_once_with_two_copies_serving_every_signal()
    {
        await using var app = await QuotaHost.StartAsync(limit: 500);
        app.Validity.Broadcasts = TimeSpan.FromHours(72);
        var (tenantId, _) = await app.OrganizationAsync();
        var (neighborId, _) = await app.OrganizationAsync();
        var big = await app.AddAsync(tenantId, contacts: 1_000, TimeSpan.FromHours(70));
        app.Clock.Advance(TimeSpan.FromSeconds(1));
        var small = await app.AddAsync(tenantId, contacts: 20, TimeSpan.FromHours(70));
        var neighbor = await app.AddAsync(neighborId, contacts: 30);
        app.Copies = 2;

        await app.AdvanceAsync(TimeSpan.FromMinutes(1));
        Assert.Equal((530, 530), (app.Meta.Total, app.Meta.People));
        Assert.Equal(WhatsAppBroadcastStatus.Sent, (await app.StateAsync(neighborId, neighbor)).Status);
        await app.AdvanceAsync(TimeSpan.FromHours(24) + TimeSpan.FromMinutes(10));
        // Entran los quinientos que faltaban de la que más espera, y la otra sigue para mañana.
        Assert.Equal(WhatsAppBroadcastStatus.Sent, (await app.StateAsync(tenantId, big)).Status);
        Assert.Equal(WhatsAppBroadcastStatus.Scheduled, (await app.StateAsync(tenantId, small)).Status);
        await app.AdvanceAsync(TimeSpan.FromHours(24) + TimeSpan.FromMinutes(10));
        Assert.Equal(WhatsAppBroadcastStatus.Sent, (await app.StateAsync(tenantId, small)).Status);
        Assert.Equal((1_050, 1_050), (app.Meta.Total, app.Meta.People));
        app.AssertOnlyClosings();
    }

    /// <summary>
    /// Alguien cancela una difusión en pausa con la cola llena: los lugares que devuelve son de la que está esperando, que sale en el momento.
    /// </summary>
    [Fact]
    public async Task Cancelling_a_paused_broadcast_gives_its_places_to_the_one_that_waits()
    {
        await using var app = await QuotaHost.StartAsync(limit: 2);
        var (tenantId, number) = await app.OrganizationAsync();
        var cancelled = await app.AddAsync(tenantId, contacts: 2);
        await app.SignalsAsync();
        app.Clock.Advance(TimeSpan.FromSeconds(1));
        var waiting = await app.AddAsync(tenantId, contacts: 2);
        await app.SignalsAsync();
        Assert.Equal((WhatsAppBroadcastStatus.Scheduled, null, "Pending, Pending"), await app.StateAsync(tenantId, waiting));

        await PauseAsync(app.Host, tenantId, cancelled);
        await app.CancelAsync(tenantId, cancelled);
        await app.AdvanceAsync(TimeSpan.FromMinutes(1));

        Assert.Equal((WhatsAppBroadcastStatus.Cancelled, null, "Pending, Pending"), await app.StateAsync(tenantId, cancelled));
        Assert.Equal((WhatsAppBroadcastStatus.Sent, null, "Sent, Sent"), await app.StateAsync(tenantId, waiting));
        Assert.Equal(2, app.Meta.Total);
        Assert.NotEmpty(number);
    }
}

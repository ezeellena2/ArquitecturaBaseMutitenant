using System.Data.Common;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Messaging;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Legal;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Legal;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Queues;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>
/// El aviso sin el trabajo de respaldo: cada espera deja su señal, la señal la entrega su consumidor (<see cref="WaitingNoticeWorld"/>)
/// y atender termina el período en la misma transacción.
/// </summary>
public sealed partial class WhatsAppWaitingNoticeTests
{
    [Fact]
    public async Task A_period_ends_when_the_last_chat_is_attended_even_if_another_enters_before_any_signal_is_consumed()
    {
        await using var world = new WaitingNoticeWorld(factory);
        var desk = await world.OrganizationAsync(Ct);
        var team = await desk.TeamAsync(10, Ct);
        var first = await desk.WaitAsync(team, minutesAgo: 15, Ct);
        var second = await desk.WaitAsync(team, minutesAgo: 14, Ct);
        await world.DeliverAsync(Ct);
        Assert.Equal($"Tenés 2 chats esperando en {team.Name}", Assert.Single(await desk.EmailsAsync(Ct)).Subject);

        // La bandeja nunca se vacía: aunque ya no queda ninguno de los que se avisaron, sigue el mismo período.
        await desk.TakeAsync(first, Ct);
        var third = await desk.WaitAsync(team, minutesAgo: 13, Ct);
        await desk.TakeAsync(second, Ct);
        await world.DeliverAsync(Ct);
        Assert.Single(await desk.EmailsAsync(Ct));
        Assert.True(await desk.IsMarkedAsync(team, Ct));

        // Se vacía y otro entra antes de que se consuma nada: es otro período.
        await desk.TakeAsync(third, Ct);
        await desk.WaitAsync(team, minutesAgo: 12, Ct);
        await world.DeliverAsync(Ct);
        Assert.Equal([$"Tenés 2 chats esperando en {team.Name}", $"Tenés 1 chat esperando en {team.Name}"],
            (await desk.EmailsAsync(Ct)).Select(email => email.Subject));
    }

    [Fact]
    public async Task Two_people_attending_the_last_two_chats_at_once_end_the_period()
    {
        var hold = new CommitHold(context => context.ChangeTracker.Entries<WhatsAppChat>().Any(entry => entry.Entity.IsTaken));
        await using var world = new WaitingNoticeWorld(factory, configure: hold.Install);
        var desk = await world.OrganizationAsync(Ct);
        var team = await desk.TeamAsync(10, Ct);
        var first = await desk.WaitAsync(team, minutesAgo: 15, Ct);
        var second = await desk.WaitAsync(team, minutesAgo: 14, Ct);
        await world.DeliverAsync(Ct);
        Assert.Single(await desk.EmailsAsync(Ct));

        // Cada una ve que el chat de la otra todavía espera: solo la segunda, después de esperar a la primera, sabe que no queda ninguno.
        var (one, two) = await hold.RaceAsync(world.Host.Services, () => desk.TakeAsync(first, Ct), () => desk.TakeAsync(second, Ct), Ct);
        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.OK), (await one, await two));

        await desk.WaitAsync(team, minutesAgo: 13, Ct);
        await world.DeliverAsync(Ct);
        Assert.Equal(2, (await desk.EmailsAsync(Ct)).Count);
    }

    [Fact]
    public async Task Attending_the_last_chat_while_its_notice_is_being_saved_ends_the_period()
    {
        var hold = new CommitHold(context => context.ChangeTracker.Entries<WhatsAppTeamNotice>().Any());
        await using var world = new WaitingNoticeWorld(factory, configure: hold.Install);
        var desk = await world.OrganizationAsync(Ct);
        var team = await desk.TeamAsync(10, Ct);
        var chat = await desk.WaitAsync(team, minutesAgo: 15, Ct);
        var signal = Assert.Single(world.Pending).Message;

        // La marca todavía sin confirmar no la ve nadie: quien atiende espera a que la vuelta termine para borrarla.
        var (notified, taken) = await hold.RaceAsync(world.Host.Services, async () =>
        {
            await WaitingNoticeWorld.ConsumeAsync(world.Host, signal, Ct);
            return HttpStatusCode.OK;
        }, () => desk.TakeAsync(chat, Ct), Ct);
        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.OK), (await notified, await taken));
        Assert.Single(await desk.EmailsAsync(Ct));

        await desk.WaitAsync(team, minutesAgo: 14, Ct);
        await world.DeliverAsync(Ct);
        Assert.Equal(2, (await desk.EmailsAsync(Ct)).Count);
    }

    [Fact]
    public async Task An_early_signal_comes_back_when_what_it_covers_is_due_and_never_multiplies()
    {
        await using var world = new WaitingNoticeWorld(factory);
        var desk = await world.OrganizationAsync(Ct);
        var team = await desk.TeamAsync(10, Ct);
        var first = await desk.WaitAsync(team, minutesAgo: 3, Ct);
        await desk.WaitAsync(team, minutesAgo: 1, Ct);
        Assert.Equal(2, world.Pending.Count);

        // Con el plazo más largo, las señales de los 10 minutos llegan antes de tiempo. Una más sigue el plazo nuevo del equipo.
        await desk.SaveTeamAsync(team, 15, Ct);
        await world.AdvanceAsync(TimeSpan.FromMinutes(8), Ct);
        await desk.TakeAsync(first, Ct);
        await world.AdvanceAsync(TimeSpan.FromMinutes(5), Ct);
        Assert.Empty(await desk.EmailsAsync(Ct));
        Assert.InRange(world.Pending.Count, 1, 2);

        // El otro cumple los 15 minutos después de que venció el plazo del que ya atendieron.
        await world.AdvanceAsync(TimeSpan.FromMinutes(2), Ct);
        Assert.Contains("Espera hace 15 minutos.", Assert.Single(await desk.EmailsAsync(Ct)).TextBody, StringComparison.Ordinal);
        Assert.Empty(world.Pending);

        // Con el reloj de una copia corrido, la que llega segundos antes vuelve una sola vez, no en un bucle.
        await desk.SignInAsync(Ct);
        await desk.SaveTeamAsync(team, null, Ct);
        await desk.SaveTeamAsync(team, 30, Ct);
        world.FreezeClock();
        await world.AdvanceAsync(Assert.Single(world.Pending).DueAt - world.Now - TimeSpan.FromSeconds(5), Ct);
        var early = Assert.Single(world.Pending);
        await WaitingNoticeWorld.ConsumeAsync(world.Host, early.Message, Ct);
        Assert.Equal(2, world.Pending.Count);
        Assert.True(world.Pending[1].Delay >= TimeSpan.FromSeconds(30));

        // Una señal de la versión anterior no dice por quién va: revisa y no se vuelve a agendar.
        await WaitingNoticeWorld.ConsumeAsync(world.Host, new CheckWhatsAppWaitingNotices(desk.TenantId), Ct);
        Assert.Equal(2, world.Pending.Count);
        Assert.Single(await desk.EmailsAsync(Ct));
    }

    [Fact]
    public async Task A_signal_cut_before_saving_or_delivered_again_sends_one_email()
    {
        await using var world = new WaitingNoticeWorld(factory, configure: new CutBeforeMarking().Install);
        var desk = await world.OrganizationAsync(Ct);
        var team = await desk.TeamAsync(10, Ct);
        await desk.WaitAsync(team, minutesAgo: 15, Ct);
        var signal = Assert.Single(world.Pending).Message;

        // Se corta antes de confirmar: no quedan ni el correo ni la marca, y la señal puede repetirse.
        await Assert.ThrowsAsync<ExpectedCommitFailure>(() => WaitingNoticeWorld.ConsumeAsync(world.Host, signal, Ct));
        Assert.Empty(await desk.EmailsAsync(Ct));
        Assert.False(await desk.IsMarkedAsync(team, Ct));

        // Dos copias a la vez y otra más después de guardar, porque se cortó antes de confirmarle al transporte.
        await Task.WhenAll(WaitingNoticeWorld.ConsumeAsync(world.Host, signal, Ct), WaitingNoticeWorld.ConsumeAsync(world.Host, signal, Ct));
        await WaitingNoticeWorld.ConsumeAsync(world.Host, signal, Ct);
        Assert.Single(await desk.EmailsAsync(Ct));

        // Por eso una interrupción la reintenta en lugar de dejarla para el trabajo de respaldo.
        Assert.Equal(QueuedMessageInterruption.Retry, world.Host.Services.GetRequiredService<QueuedMessageCatalog>().All
            .Single(definition => definition.MessageType == typeof(CheckWhatsAppWaitingNotices)).OnInterruption);
    }

    [Fact]
    public async Task Sending_a_form_to_the_last_chat_ends_the_period()
    {
        await using var world = FormsWorld();
        var desk = await world.OrganizationAsync(Ct);
        var team = await desk.TeamAsync(10, Ct);
        var chat = await desk.WaitAsync(team, minutesAgo: 15, Ct);
        await SendGreetingAsync(world);
        await world.DeliverAsync(Ct);
        Assert.Single(await desk.EmailsAsync(Ct));

        // Mandar el formulario toma el chat, como responderle.
        await SendFormAsync(world, desk, chat);

        await desk.WaitAsync(team, minutesAgo: 14, Ct);
        await world.DeliverAsync(Ct);
        Assert.Equal(2, (await desk.EmailsAsync(Ct)).Count);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_answer_to_a_form_starts_a_wait(bool recognized)
    {
        await using var world = FormsWorld();
        var desk = await world.OrganizationAsync(Ct);
        var team = await desk.TeamAsync(10, Ct);
        var phone = WhatsAppAttentionJourney.NewPhone();
        var chat = await desk.ReceiveAsync(minutesAgo: 3, Ct, phone);
        await SendGreetingAsync(world);
        var token = "desconocido";
        if (recognized) token = await SendFormAsync(world, desk, chat);
        else await desk.ReplyAsync(chat, Ct);

        // Pasa al equipo ya respondido: no espera nadie hasta que la persona conteste.
        await desk.TransferAsync(chat, Ct, teamId: team.Id);
        Assert.Empty(world.Pending);
        await WhatsAppFlowRepliesTests.SendNfmReplyWebhookAsync(world.Host, desk.Visitor, desk.Number, phone,
            "wamid.reply." + Guid.NewGuid().ToString("N"), JsonSerializer.Serialize(new { flow_token = token }), world.Now);

        Assert.Single(world.Pending);
        await world.AdvanceAsync(TimeSpan.FromMinutes(11), Ct);
        Assert.Equal($"Tenés 1 chat esperando en {team.Name}", Assert.Single(await desk.EmailsAsync(Ct)).Subject);
    }

    [Fact]
    public async Task Returning_the_last_chat_to_the_assistant_ends_the_period()
    {
        var agent = new WhatsAppAssistantTurnTests.FakeAgent();
        await using var world = AssistantWorld(agent);
        var desk = await world.OrganizationAsync(Ct);
        await WhatsAppAssistantTurnTests.EnableAssistantAsync(world.Host.Services, desk.TenantId);
        var team = await desk.TeamAsync(10, Ct);
        var chat = await desk.WaitAsync(team, minutesAgo: 15, Ct);
        await world.DeliverAsync(Ct);
        Assert.Single(await desk.EmailsAsync(Ct));

        using (var returned = await WhatsAppAttentionJourney.PostAsync(desk.Client, $"{desk.Conversations}/{chat}/assistant-mode",
            new { pinned = false, version = await desk.VersionAsync(chat, Ct) }, Ct))
            Assert.True(returned.StatusCode == HttpStatusCode.OK, await returned.Content.ReadAsStringAsync(Ct));

        await desk.WaitAsync(team, minutesAgo: 14, Ct);
        await world.DeliverAsync(Ct);
        Assert.Equal(2, (await desk.EmailsAsync(Ct)).Count);
    }

    [Fact]
    public async Task Marking_the_last_chat_as_resolved_without_taking_it_ends_the_period()
    {
        await using var world = new WaitingNoticeWorld(factory);
        var desk = await world.OrganizationAsync(Ct);
        var team = await desk.TeamAsync(10, Ct);
        var chat = await desk.WaitAsync(team, minutesAgo: 15, Ct);
        await world.DeliverAsync(Ct);
        Assert.Single(await desk.EmailsAsync(Ct));

        await ResolveAsync(desk, chat);

        // Nadie lo tomó, pero ya no cuenta: el que entra después vuelve a avisar, y es el único.
        await desk.WaitAsync(team, minutesAgo: 14, Ct);
        await world.DeliverAsync(Ct);
        Assert.Equal([$"Tenés 1 chat esperando en {team.Name}", $"Tenés 1 chat esperando en {team.Name}"],
            (await desk.EmailsAsync(Ct)).Select(email => email.Subject));
    }

    /// <summary>
    /// Un chat resuelto no espera a nadie, aunque su último mensaje siga sin respuesta: ni al pasarlo a otro equipo, ni al soltarlo porque
    /// quien lo tenía perdió el acceso. Vuelve a esperar cuando la otra parte escribe.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_resolved_chat_does_not_wait_again_when_it_is_moved_or_released(bool released)
    {
        await using var world = new WaitingNoticeWorld(factory);
        var desk = await world.OrganizationAsync(Ct);
        var team = await desk.TeamAsync(10, Ct);
        var phone = WhatsAppAttentionJourney.NewPhone();
        var chat = await desk.ReceiveAsync(minutesAgo: 3, Ct, phone);
        await desk.TransferAsync(chat, Ct, teamId: team.Id);
        if (released)
        {
            using var client = WhatsAppAttentionJourney.Client(world.Host);
            var leaving = await AccountJourney.RegisterAsync(world.Host, client, Ct);
            await WhatsAppFormSendTests.AddMemberWithPermissionsAsync(factory, desk.TenantId, leaving.UserId, Permissions.WhatsApp.Customers);
            var memberId = await world.MemberIdAsync(desk.TenantId, leaving.UserId, Ct);
            await desk.TransferAsync(chat, Ct, memberId: memberId);
            await ResolveAsync(desk, chat);
            var version = (await WhatsAppAttentionJourney.JsonAsync(await desk.Client.GetAsync($"/api/users/{memberId}", Ct), Ct))
                .GetProperty("version").GetUInt32();
            using var suspended = await desk.Client.PutAsJsonAsync($"/api/users/{memberId}/status", new { isActive = false, version }, Ct);
            Assert.True(suspended.StatusCode == HttpStatusCode.OK, await suspended.Content.ReadAsStringAsync(Ct));
        }
        else
        {
            await ResolveAsync(desk, chat);
            team = await desk.TeamAsync(10, Ct);
            await desk.TransferAsync(chat, Ct, teamId: team.Id);
        }

        await world.AdvanceAsync(TimeSpan.FromMinutes(11), Ct);
        Assert.Empty(await desk.EmailsAsync(Ct));
        Assert.False((await ChatAsync(desk, chat)).IsTaken);

        await desk.ReceiveAsync(minutesAgo: 0, Ct, phone, "Otra consulta");
        await world.AdvanceAsync(TimeSpan.FromMinutes(11), Ct);
        Assert.Equal($"Tenés 1 chat esperando en {team.Name}", Assert.Single(await desk.EmailsAsync(Ct)).Subject);
    }

    [Fact]
    public async Task A_chat_the_assistant_attends_waits_for_a_person_only_from_its_handoff()
    {
        var agent = new WhatsAppAssistantTurnTests.FakeAgent { HandsOff = true };
        await using var world = AssistantWorld(agent);
        var desk = await world.OrganizationAsync(Ct);
        await WhatsAppAssistantTurnTests.EnableAssistantAsync(world.Host.Services, desk.TenantId);
        await SetCustomersAttentionAsync(world, desk, WhatsAppAttentionMode.Assistant);
        var team = await desk.TeamAsync(10, Ct);
        var attended = await desk.RouteToTeamAsync(team, minutesAgo: 25, Ct);
        var derived = await desk.RouteToTeamAsync(team, minutesAgo: 20, Ct);
        Assert.Equal(WhatsAppAttentionMode.Assistant, (await ChatAsync(desk, derived)).AttentionMode);

        // Los contesta el asistente: ni dejan señal ni cuentan cuando llega otra.
        await WaitingNoticeWorld.ConsumeAsync(world.Host, new CheckWhatsAppWaitingNotices(desk.TenantId), Ct);
        await world.AdvanceAsync(TimeSpan.FromMinutes(1), Ct);
        Assert.Empty(await desk.EmailsAsync(Ct));

        // Derivó uno: la cantidad y la espera cuentan solo ese, desde que lo derivó.
        await HandOverAsync(world, desk, await ChatAsync(desk, derived));
        await world.AdvanceAsync(TimeSpan.FromMinutes(9), Ct);
        Assert.Empty(await desk.EmailsAsync(Ct));
        await world.AdvanceAsync(TimeSpan.FromMinutes(2), Ct);
        var email = Assert.Single(await desk.EmailsAsync(Ct));
        Assert.Equal($"Tenés 1 chat esperando en {team.Name}", email.Subject);
        Assert.Contains("Espera hace 10 minutos.", email.TextBody, StringComparison.Ordinal);

        // Al atenderlo no queda nadie esperando a una persona, aunque el asistente siga con el otro.
        await desk.TakeAsync(derived, Ct);
        Assert.False(await desk.IsMarkedAsync(team, Ct));

        // Sin el módulo del asistente nadie contesta ese otro: espera a una persona desde que escribió.
        await ChangeAssistantAsync(world, desk, enabled: false);
        await world.DeliverAsync(Ct);
        Assert.Equal(2, (await desk.EmailsAsync(Ct)).Count);
        Assert.Equal(WhatsAppAttentionMode.Assistant, (await ChatAsync(desk, attended)).AttentionMode);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_handed_off_chat_keeps_waiting_in_another_team_unless_it_was_answered_from_the_phone(bool answeredFromPhone)
    {
        var agent = new WhatsAppAssistantTurnTests.FakeAgent { HandsOff = true };
        await using var world = AssistantWorld(agent);
        var desk = await world.OrganizationAsync(Ct);
        await WhatsAppAssistantTurnTests.EnableAssistantAsync(world.Host.Services, desk.TenantId);
        await SetCustomersAttentionAsync(world, desk, WhatsAppAttentionMode.Assistant);
        var chat = await desk.RouteToTeamAsync(await desk.TeamAsync(10, Ct), minutesAgo: 5, Ct);
        await HandOverAsync(world, desk, await ChatAsync(desk, chat));
        // El último mensaje es la despedida del asistente, no una respuesta de alguien.
        Assert.False((await ChatAsync(desk, chat)).AwaitingReply);
        if (answeredFromPhone) await AnswerFromPhoneAsync(world, desk, chat);

        var other = await desk.TeamAsync(10, Ct);
        await desk.TransferAsync(chat, Ct, teamId: other.Id);
        await world.AdvanceAsync(TimeSpan.FromMinutes(11), Ct);
        string[] expected = answeredFromPhone ? [] : [$"Tenés 1 chat esperando en {other.Name}"];
        Assert.Equal(expected, (await desk.EmailsAsync(Ct)).Select(email => email.Subject));
    }

    [Fact]
    public async Task The_chats_of_a_deleted_account_wait_again_in_their_team()
    {
        await using var world = new WaitingNoticeWorld(factory);
        var desk = await world.OrganizationAsync(Ct);
        var team = await desk.TeamAsync(10, Ct);
        using var client = WhatsAppAttentionJourney.Client(world.Host);
        var leaving = await AccountJourney.RegisterAsync(world.Host, client, Ct);
        await WhatsAppFormSendTests.AddMemberWithPermissionsAsync(factory, desk.TenantId, leaving.UserId, Permissions.WhatsApp.Customers);
        var chat = await desk.WaitAsync(team, minutesAgo: 3, Ct);
        await desk.TransferAsync(chat, Ct, memberId: await world.MemberIdAsync(desk.TenantId, leaving.UserId, Ct));
        await world.AdvanceAsync(TimeSpan.FromMinutes(8), Ct);
        Assert.Empty(world.Pending);

        await DeleteAccountAsync(world.Host, leaving.UserId, desk.TenantId);
        await world.DeliverAsync(Ct);
        Assert.Equal($"Tenés 1 chat esperando en {team.Name}", Assert.Single(await desk.EmailsAsync(Ct)).Subject);
    }

    [Fact]
    public async Task A_team_set_to_no_notice_notifies_again_when_it_is_turned_back_on()
    {
        await using var world = new WaitingNoticeWorld(factory);
        var desk = await world.OrganizationAsync(Ct);
        var team = await desk.TeamAsync(10, Ct);
        await desk.WaitAsync(team, minutesAgo: 15, Ct);
        await world.DeliverAsync(Ct);
        Assert.Single(await desk.EmailsAsync(Ct));

        // Cambiar solo el plazo no corta el período.
        await desk.SaveTeamAsync(team, 15, Ct);
        await world.AdvanceAsync(TimeSpan.FromMinutes(1), Ct);
        Assert.Single(await desk.EmailsAsync(Ct));

        await desk.SaveTeamAsync(team, null, Ct);
        Assert.False(await desk.IsMarkedAsync(team, Ct));
        await world.DeliverAsync(Ct);
        Assert.Single(await desk.EmailsAsync(Ct));

        await desk.SaveTeamAsync(team, 10, Ct);
        await world.DeliverAsync(Ct);
        Assert.Equal(2, (await desk.EmailsAsync(Ct)).Count);
    }

    [Fact]
    public async Task A_team_nobody_can_be_written_to_is_not_marked_and_notifies_when_someone_joins()
    {
        await using var world = new WaitingNoticeWorld(factory);
        var desk = await world.OrganizationAsync(Ct);
        var withoutEmail = await OrganizationJourney.AddNamedMemberAsync(factory, desk.TenantId, "Sin correo", Ct);
        var team = await desk.TeamAsync(10, Ct, withoutEmail);
        await desk.WaitAsync(team, minutesAgo: 15, Ct);
        await world.DeliverAsync(Ct);
        Assert.False(await desk.IsMarkedAsync(team, Ct));

        // El Dueño entra al equipo con el chat todavía esperando.
        await desk.SaveTeamAsync(team, 10, Ct);
        await world.DeliverAsync(Ct);
        Assert.Single(await desk.EmailsAsync(Ct));
        Assert.True(await desk.IsMarkedAsync(team, Ct));
    }

    [Fact]
    public async Task The_assistant_expiry_survives_an_early_delivery_and_an_older_expiry_cannot_notify()
    {
        await using var world = AssistantWorld(new WhatsAppAssistantTurnTests.FakeAgent());
        var desk = await world.OrganizationAsync(Ct);
        await WhatsAppAssistantTurnTests.EnableAssistantAsync(world.Host.Services, desk.TenantId);
        await SetCustomersAttentionAsync(world, desk, WhatsAppAttentionMode.Assistant);
        var team = await desk.TeamAsync(10, Ct);
        await desk.RouteToTeamAsync(team, 15, Ct);
        var today = DateOnly.FromDateTime(world.Now.UtcDateTime);
        await ChangeAssistantAsync(world, desk, true, today.AddDays(2));
        await world.DeliverAsync(Ct);
        await ChangeAssistantAsync(world, desk, true, today.AddDays(90));
        await world.DeliverAsync(Ct);
        Assert.Contains(world.Pending, item => item.Delay > TimeSpan.FromDays(80));
        await world.AdvanceAsync(TimeSpan.FromDays(6), Ct);
        Assert.Empty(await desk.EmailsAsync(Ct));
        // La entrega anticipada consume el único sobre. El vencimiento depende de que se agende de nuevo.
        var expiry = Assert.IsType<CheckWhatsAppWaitingNotices>(Assert.Single(world.Pending).Message);
        Assert.NotNull(expiry.AssistantExpiryUtc);
        world.LoseQueue();
        await WaitingNoticeWorld.ConsumeAsync(world.Host, expiry, Ct);
        Assert.Equal(expiry, Assert.Single(world.Pending).Message);
        Assert.Empty(await desk.EmailsAsync(Ct));
        await world.AdvanceAsync(TimeSpan.FromDays(90), Ct);
        Assert.Single(await desk.EmailsAsync(Ct));
        Assert.Empty(world.Pending);
    }

    [Fact]
    public async Task Startup_recovers_lost_and_future_waits_twice_but_only_once_per_period()
    {
        await using var isolated = new ApiFactory();
        await isolated.InitializeAsync();
        await using var world = new WaitingNoticeWorld(isolated);
        var desk = await world.OrganizationAsync(Ct);
        var platform = await world.PlatformAsync(Ct);
        var team = await desk.TeamAsync(10, Ct);
        await desk.WaitAsync(team, 3, Ct);
        await platform.WaitAsync(await platform.TeamAsync(10, Ct), 15, Ct);
        world.LoseQueue();
        world.FreezeClock();

        await RecoverAsync(world);
        await RecoverAsync(world);
        await world.DeliverAsync(Ct);
        Assert.Empty(await desk.EmailsAsync(Ct));
        Assert.Single(await platform.EmailsAsync(Ct));
        await world.AdvanceAsync(TimeSpan.FromMinutes(8), Ct);
        Assert.Single(await desk.EmailsAsync(Ct));
        Assert.Equal(2, world.Pending.Count(item => item.Delay == TimeSpan.FromHours(1)));

        // Una copia anterior confirma otro chat durante el despliegue y pierde la señal.
        await desk.SignInAsync(Ct);
        await desk.WaitAsync(await desk.TeamAsync(10, Ct), 15, Ct);
        world.LoseImmediateSignals();
        await world.AdvanceAsync(TimeSpan.FromMinutes(55), Ct);
        Assert.Equal(2, (await desk.EmailsAsync(Ct)).Count);
        Assert.Single(await platform.EmailsAsync(Ct));
        Assert.Empty(world.Pending);
    }

    [Fact]
    public async Task A_shorter_limit_sees_an_incoming_wait_even_when_the_message_is_not_committed_yet()
    {
        var hold = new CommitHold(db => db.ChangeTracker.Entries<WhatsAppChat>().Any());
        await using var world = new WaitingNoticeWorld(factory, configure: hold.Install);
        var desk = await world.OrganizationAsync(Ct);
        var team = await desk.TeamAsync(30, Ct);
        var chat = await desk.WaitAsync(team, 20, Ct);
        await ResolveAsync(desk, chat);
        var phone = (await ChatAsync(desk, chat)).WaId;
        var (arrival, edit) = await hold.RaceAsync(world.Host.Services,
            () => desk.ReceiveAsync(11, Ct, phone, "Espero una respuesta"),
            async () => { await desk.SaveTeamAsync(team, 10, Ct); return chat; }, Ct);
        Assert.Equal(await edit, await arrival);
        await world.DeliverAsync(Ct);
        Assert.Single(await desk.EmailsAsync(Ct));
        await world.AdvanceAsync(TimeSpan.FromMinutes(35), Ct);
        Assert.Single(await desk.EmailsAsync(Ct));
    }

    [Fact]
    public async Task A_waiting_signal_retries_for_a_day_then_stops()
    {
        await using var world = new WaitingNoticeWorld(factory);
        var signal = world.Host.Services.GetRequiredService<QueuedMessageCatalog>().All
            .Single(item => item.MessageType == typeof(CheckWhatsAppWaitingNotices));
        Assert.Equal(QueuedMessageDefinition.DoublingDelays(TimeSpan.FromSeconds(30), TimeSpan.FromHours(1), TimeSpan.FromDays(1)),
            signal.RetryDelays);
        var desk = await world.OrganizationAsync(Ct);
        await ExpiredDispatch.DeliverAsync(factory, world.Host.Services, new CheckWhatsAppWaitingNotices(desk.TenantId), Ct, exhausted: true);
        Assert.True(signal.RetriesFailures);
        Assert.Equal(QueuedMessageInterruption.Retry, signal.OnInterruption);
    }

    [Fact]
    public async Task Verifying_the_only_email_in_a_waiting_team_wakes_it()
    {
        await using var world = new WaitingNoticeWorld(factory);
        var desk = await world.OrganizationAsync(Ct);
        var team = await desk.TeamAsync(10, Ct);
        await using var scope = world.Host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        Assert.True((await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            await services.GetRequiredService<IUserRepository>().SetPrimaryContactAsync(desk.Account.UserId, null, null, ct);
            var db = services.GetRequiredService<ApplicationDbContext>();
            db.LoginMethods.RemoveRange(await db.LoginMethods
                .Where(row => row.UserId == desk.Account.UserId && row.Type == LoginMethodType.Email).ToArrayAsync(ct));
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct)).IsSuccess);
        Assert.Null(await desk.ReadAsync(db => db.Users.AsNoTracking()
            .Where(user => user.Id == desk.Account.UserId).Select(user => user.Email).SingleAsync(Ct)));
        await desk.WaitAsync(team, 15, Ct);
        await world.DeliverAsync(Ct);
        Assert.False(await desk.IsMarkedAsync(team, Ct));

        var email = $"{Guid.NewGuid():N}@example.test";
        using var added = await AccountJourney.PostAsync(desk.Client, "/api/me/login-methods", new { email }, Ct);
        Assert.Equal(HttpStatusCode.Accepted, added.StatusCode);
        await world.DeliverAsync(Ct);
        Assert.False(await desk.IsMarkedAsync(team, Ct));
        var id = (await added.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("methodId").GetGuid();
        var code = await PickupCodeReader.ReadAsync(world.Host.Services, email, Ct);
        using var verified = await AccountJourney.PostAsync(desk.Client, $"/api/me/login-methods/{id}/verify", new { code }, Ct);
        Assert.True(verified.IsSuccessStatusCode, await verified.Content.ReadAsStringAsync(Ct));
        await world.DeliverAsync(Ct);
        Assert.Single(await EmailsAsync(world.Host, email));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_only_recipient_returns_as_a_member_or_as_an_account(bool membership)
    {
        await using var world = new WaitingNoticeWorld(factory);
        var desk = await world.OrganizationAsync(Ct);
        using var client = WhatsAppAttentionJourney.Client(world.Host);
        var member = await AccountJourney.RegisterAsync(world.Host, client, Ct);
        await WhatsAppFormSendTests.AddMemberWithPermissionsAsync(factory, desk.TenantId, member.UserId, Permissions.WhatsApp.Customers);
        var memberId = await world.MemberIdAsync(desk.TenantId, member.UserId, Ct);
        var team = await desk.TeamAsync(10, Ct, memberId);
        using var op = await OperatorAsync(world);
        await SetAsync(false);
        await desk.WaitAsync(team, 15, Ct);
        await world.DeliverAsync(Ct);
        Assert.False(await desk.IsMarkedAsync(team, Ct));
        await SetAsync(true);
        await world.DeliverAsync(Ct);
        Assert.True(await desk.IsMarkedAsync(team, Ct));
        Assert.Single(await EmailsAsync(world.Host, member.Email.Value));

        async Task SetAsync(bool active)
        {
            var path = $"/api/users/{memberId}";
            using var saved = membership
                ? await desk.Client.PutAsJsonAsync(path + "/status", new
                {
                    isActive = active,
                    version = (await desk.Client.GetFromJsonAsync<JsonElement>(path, Ct)).GetProperty("version").GetUInt32(),
                }, Ct)
                : await PlatformJourney.PostAsync(op, $"/api/platform/accounts/{member.UserId}/{(active ? "reactivate" : "suspend")}",
                    new { reason = "Prueba del aviso de espera" }, Ct);
            Assert.True(saved.IsSuccessStatusCode, await saved.Content.ReadAsStringAsync(Ct));
        }
    }

    [Fact]
    public async Task A_suspended_organization_gets_no_notice_until_it_is_active_again()
    {
        await using var world = new WaitingNoticeWorld(factory);
        var suspended = await world.OrganizationAsync(Ct);
        var other = await world.OrganizationAsync(Ct);
        var team = await suspended.TeamAsync(10, Ct);
        await suspended.WaitAsync(team, minutesAgo: 15, Ct);
        await other.WaitAsync(await other.TeamAsync(10, Ct), minutesAgo: 15, Ct);
        await ChangeOrganizationAsync(world.Host, suspended.TenantId, organization => organization.Suspend());

        await world.DeliverAsync(Ct);
        Assert.Empty(await suspended.EmailsAsync(Ct));
        Assert.False(await suspended.IsMarkedAsync(team, Ct));
        Assert.Single(await other.EmailsAsync(Ct));

        await ChangeOrganizationAsync(world.Host, suspended.TenantId, organization => organization.Activate());
        await world.DeliverAsync(Ct);
        Assert.Single(await suspended.EmailsAsync(Ct));
    }

    [Fact]
    public async Task Each_organization_and_the_platform_keep_their_own_period()
    {
        await using var isolated = new ApiFactory();
        await isolated.InitializeAsync();
        await using var world = new WaitingNoticeWorld(isolated);
        WaitingNoticeWorld.Desk[] desks = [await world.OrganizationAsync(Ct), await world.OrganizationAsync(Ct), await world.PlatformAsync(Ct)];
        var waiting = new List<(WaitingNoticeWorld.Desk Desk, WaitingNoticeWorld.Team Team, Guid Chat)>();
        foreach (var desk in desks)
        {
            var team = await desk.TeamAsync(10, Ct);
            waiting.Add((desk, team, await desk.WaitAsync(team, minutesAgo: 15, Ct)));
        }
        await world.DeliverAsync(Ct);
        await AssertEmailsAsync(1, 1, 1);

        // Atender en una no toca el período de las otras.
        await waiting[0].Desk.TakeAsync(waiting[0].Chat, Ct);
        await EnterAsync(minutesAgo: 14);
        await AssertEmailsAsync(2, 1, 1);

        // Con la bandeja de Plataforma vacía, su equipo también empieza otro período.
        await waiting[2].Desk.TakeAsync(waiting[2].Chat, Ct);
        Assert.True(await waiting[2].Desk.IsMarkedAsync(waiting[2].Team, Ct));
        await waiting[2].Desk.TakeAsync(waiting[^1].Chat, Ct);
        Assert.False(await waiting[2].Desk.IsMarkedAsync(waiting[2].Team, Ct));
        await EnterAsync(minutesAgo: 13);
        await AssertEmailsAsync(2, 1, 2);

        async Task EnterAsync(int minutesAgo)
        {
            foreach (var (desk, team, _) in waiting.Take(3).ToArray())
                waiting.Add((desk, team, await desk.WaitAsync(team, minutesAgo, Ct)));
            await world.DeliverAsync(Ct);
        }

        async Task AssertEmailsAsync(params int[] expected)
        {
            var sent = new List<int>();
            foreach (var desk in desks) sent.Add((await desk.EmailsAsync(Ct)).Count);
            Assert.Equal(expected, sent);
        }
    }

    /// <summary>Un host con el asistente simulado, sin proveedor de IA.</summary>
    private WaitingNoticeWorld AssistantWorld(WhatsAppAssistantTurnTests.FakeAgent agent, ApiFactory? isolated = null) => new(isolated ?? factory,
        WhatsAppAttentionJourney.Host(isolated ?? factory, new FakeGraph()).WithFakeCloud(), builder => builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<IConversationAgent>(agent);
            services.AddSingleton<IConversationAgentReader>(agent);
        }));

    /// <summary>Un host que publica formularios sin llamar a Meta.</summary>
    private WaitingNoticeWorld FormsWorld() => new(factory,
        WhatsAppFormSendTests.CreateHost(factory, new FakeGraph(), new WhatsAppFormSendTests.PublishingFakeFlowClient()));

    /// <summary>Sale el saludo del bot: con un envío en curso, el chat no deja mandar un formulario.</summary>
    private static Task SendGreetingAsync(WaitingNoticeWorld world) => WhatsAppFormSendTests.DrainOutboxAsync(world.Host.Services);

    /// <summary>Manda un formulario por el chat y devuelve su código, del mensaje que quedó en la cola de salida.</summary>
    private async Task<string> SendFormAsync(WaitingNoticeWorld world, WaitingNoticeWorld.Desk desk, Guid chat)
    {
        await FormsTestData.EnableAsync(factory, desk.TenantId);
        var form = await WhatsAppFormSendTests.CreateAndPublishFormAsync(desk.Client, world.Host.Services, "Pedido", "PED", "Both", catalogId: null);
        using (var sent = await WhatsAppAttentionJourney.PostAsync(desk.Client, $"{desk.Conversations}/{chat}/forms",
            new { definitionId = form.FormId, versionId = form.VersionId, text = (string?)null }, Ct))
            Assert.True(sent.StatusCode == HttpStatusCode.Accepted, await sent.Content.ReadAsStringAsync(Ct));

        await using var scope = world.Host.Services.CreateAsyncScope();
        var payload = await desk.ReadAsync(db => db.OutboxMessages.AsNoTracking()
            .Where(message => message.TenantId == desk.TenantId && message.Channel == "whatsapp")
            .OrderByDescending(message => message.CreatedAtUtc).Select(message => message.EncryptedPayload).FirstAsync(Ct));
        return JsonSerializer.Deserialize<WhatsAppOutboundMessage>(
            scope.ServiceProvider.GetRequiredService<IPayloadProtector>().Unprotect(payload))!.Flow!.FlowToken;
    }

    /// <summary>«Marcar como resuelta», desde el menú del chat.</summary>
    private static async Task ResolveAsync(WaitingNoticeWorld.Desk desk, Guid chatId)
    {
        using var resolved = await WhatsAppAttentionJourney.PostAsync(desk.Client, $"{desk.Conversations}/{chatId}/resolve",
            new { version = await desk.VersionAsync(chatId, Ct) }, Ct);
        Assert.True(resolved.StatusCode == HttpStatusCode.OK, await resolved.Content.ReadAsStringAsync(Ct));
    }

    private static Task<WhatsAppChat> ChatAsync(WaitingNoticeWorld.Desk desk, Guid chatId) =>
        desk.ReadAsync(db => db.Set<WhatsAppChat>().AsNoTracking().SingleAsync(chat => chat.Id == chatId, Ct));

    private static async Task SetCustomersAttentionAsync(WaitingNoticeWorld world, WaitingNoticeWorld.Desk desk, WhatsAppAttentionMode mode)
    {
        await using var scope = world.Host.Services.CreateAsyncScope();
        using var organization = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(desk.TenantId);
        var attention = scope.ServiceProvider.GetRequiredService<IWhatsAppAttentionService>();
        var current = (await attention.GetAsync(Ct)).Value;
        Assert.True((await attention.SaveAsync(current with
        {
            Customers = new(mode, WhatsAppAttentionReturnRule.Never, null, current.Customers.Version),
        }, Ct)).IsSuccess);
    }

    /// <summary>El turno aplica una regla vigente de pase a una persona y abre la espera en el equipo.</summary>
    private static async Task HandOverAsync(WaitingNoticeWorld world, WaitingNoticeWorld.Desk desk, WhatsAppChat chat)
    {
        await using var scope = world.Host.Services.CreateAsyncScope();
        using var organization = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(desk.TenantId);
        var result = await scope.ServiceProvider.GetRequiredService<IQueuedMessageConsumer<RunWhatsAppAssistantTurn>>().ConsumeAsync(
            new(desk.TenantId, chat.Id, Assert.IsType<Guid>(chat.AssistantBurstMessageId), Assert.IsType<DateTime>(chat.TurnDueAtUtc), false), Ct);
        Assert.True(result.IsSuccess, result.Error.Code);
        var handed = await ChatAsync(desk, chat.Id);
        Assert.Equal(WhatsAppNeedsPersonReason.RequestedPerson, handed.NeedsPersonReason);
        Assert.NotNull(handed.NeedsPersonAtUtc);
    }

    /// <summary>Alguien le contesta desde el celular, con el número en coexistencia: Meta manda el eco.</summary>
    private static async Task AnswerFromPhoneAsync(WaitingNoticeWorld world, WaitingNoticeWorld.Desk desk, Guid chatId)
    {
        var echo = WhatsAppOrganizationInboundTests.TextEcho((await ChatAsync(desk, chatId)).WaId, "wamid.echo." + Guid.NewGuid().ToString("N"),
            "Hola, te ayudo yo", world.Now);
        using (var received = await WhatsAppAttentionJourney.WebhookAsync(desk.Visitor,
            WhatsAppOrganizationInboundTests.EchoWebhook(desk.Number, echo), Ct))
            Assert.Equal(HttpStatusCode.OK, received.StatusCode);
        await WhatsAppAttentionJourney.ProcessInboundAsync(world.Host, Ct);
    }

    /// <summary>El paso de WhatsApp de la baja de una cuenta, en la organización, como lo corre el trabajo de bajas.</summary>
    private static async Task DeleteAccountAsync(WebApplicationFactory<Program> host, Guid userId, Guid tenantId)
    {
        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var organization = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var participant = services.GetServices<IAccountDeletionParticipant>()
            .Single(value => value.GetType().Name == "WhatsAppAccountDeletionParticipant");
        var context = new AccountDeletionContext(userId, services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime, tenantId, TenantKind.Business);
        Assert.True((await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            await participant.ExecuteAsync(context, ct);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct)).IsSuccess);
    }

    /// <summary>La copia se corta una vez, con los correos y la marca escritos y todavía sin confirmar.</summary>
    private sealed class CutBeforeMarking : DbTransactionInterceptor
    {
        private int _cut;

        public void Install(IWebHostBuilder builder) => builder.ConfigureTestServices(services =>
            services.AddDbContext<ApplicationDbContext>(options => options.AddInterceptors(this)));

        public override ValueTask<InterceptionResult> TransactionCommittingAsync(DbTransaction transaction,
            TransactionEventData eventData, InterceptionResult result, CancellationToken cancellationToken = default) =>
            eventData.Context?.ChangeTracker.Entries<WhatsAppTeamNotice>().Any() == true && Interlocked.Exchange(ref _cut, 1) == 0
                ? throw new ExpectedCommitFailure()
                : ValueTask.FromResult(result);
    }

    private static Task ChangeAssistantAsync(WaitingNoticeWorld world, WaitingNoticeWorld.Desk desk, bool enabled, DateOnly? expiresOn = null) =>
        ChangeModuleAsync(world, desk, "assistant", enabled, expiresOn);

    /// <summary>Un operador prende, apaga o le pone fecha al módulo de esa organización, desde Plataforma.</summary>
    private static async Task ChangeModuleAsync(WaitingNoticeWorld world, WaitingNoticeWorld.Desk desk, string module,
        bool enabled, DateOnly? expiresOn = null)
    {
        using var op = await OperatorAsync(world);
        var version = await desk.ReadAsync(db => db.TenantFeatures.AsNoTracking()
            .Where(feature => feature.TenantId == desk.TenantId && feature.FeatureKey == module)
            .Select(feature => feature.Version).SingleAsync(Ct));
        using var saved = await op.PutAsJsonAsync($"/api/platform/tenants/{desk.TenantId:D}/features/{module}",
            new { enabled, source = expiresOn.HasValue ? "Trial" : "Manual", version, expiresOn, reason = "Cambio del módulo" }, Ct);
        Assert.True(saved.IsSuccessStatusCode, await saved.Content.ReadAsStringAsync(Ct));
    }

    private static async Task<HttpClient> OperatorAsync(WaitingNoticeWorld world)
    {
        var op = WhatsAppAttentionJourney.Client(world.Host);
        var account = await AccountJourney.RegisterAsync(world.Host, op, Ct);
        await PlatformOperators.GrantAsync(world.Host.Services, account.UserId, PlatformOperators.All, Ct);
        await AccountJourney.AuthorizeAsync(op, "platform", Ct);
        return op;
    }

    private static async Task ChangeOrganizationAsync(WebApplicationFactory<Program> host, Guid tenantId, Func<Tenant, Result> change)
    {
        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        Assert.True((await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            change((await services.GetRequiredService<ITenantRepository>().GetByIdAsync(tenantId, ct))!), CommitPolicy.OnSuccess, Ct)).IsSuccess);
    }
}

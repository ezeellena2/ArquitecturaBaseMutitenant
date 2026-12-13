using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>
/// B3 de la E11: el bot de cada número. Sin configurar responde con los valores iniciales; el menú pasa a equipos de
/// Clientes y los empleados a uno de Internos; el cliente recibe la lista, elige y le preguntan una vez por promociones;
/// fuera de horario recibe ese texto y fuera de las 24 horas no recibe nada. El bot de otra organización no se ve.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class WhatsAppAttentionBotTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Automatic_customers_wait_for_the_menu_only_with_multiple_agents_and_employees_skip_it()
    {
        await using var graph = WhatsAppAttentionJourney.Host(factory, new FakeGraph());
        await using var host = graph.WithFakeCloud();
        using var owner = WhatsAppAttentionJourney.Client(host);
        var (_, tenant) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        await WhatsAppAssistantTurnTests.EnableAssistantAsync(host.Services, tenant);
        var number = await ConnectAsync(owner);
        var numberId = await PhoneNumberIdAsync(host, number);
        var (sales, staff) = await TeamsAsync(host, tenant);
        using var bot = await owner.PutAsJsonAsync($"/api/organization/whatsapp/numbers/{number}/bot",
            Bot([Team("Ventas", sales), Reply("Horarios")], 0, staff), Ct);
        Assert.Equal(HttpStatusCode.OK, bot.StatusCode);
        var options = (await WhatsAppAttentionJourney.JsonAsync(bot, Ct)).GetProperty("menu");
        var salesChoice = BotButtons.Option(options[0].GetProperty("id").GetGuid());
        var hoursChoice = BotButtons.Option(options[1].GetProperty("id").GetGuid());

        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenantScope = services.GetRequiredService<ITenantScope>().Enter(tenant);
        var attention = services.GetRequiredService<IWhatsAppAttentionService>();
        var current = (await attention.GetAsync(Ct)).Value;
        Assert.True((await attention.SaveAsync(current with
        {
            Customers = new(WhatsAppAttentionMode.Assistant, WhatsAppAttentionReturnRule.Never, null, current.Customers.Version),
            Internal = new(WhatsAppAttentionMode.Assistant, WhatsAppAttentionReturnRule.Never, null, current.Internal.Version),
        }, Ct)).IsSuccess);
        var agents = services.GetRequiredService<IConversationAgentSettings>();
        var reader = services.GetRequiredService<IConversationAgentReader>();
        var second = (await agents.CreateAsync("Ventas", Ct)).Value;
        Assert.True(await reader.HasMultipleActiveAsync(Ct));

        using var visitor = WhatsAppAttentionJourney.Client(host);
        var customer = NewPhone();
        await InboundAsync(host, visitor, numberId, customer, Text("Hola"));
        var (started, _, initialMessages) = await CustomerChatAsync(host, tenant, customer);
        var menuId = Assert.IsType<Guid>(started.AssistantTeamMenuOutboxId);
        Assert.Contains(initialMessages, message => message.OutboxMessageId == menuId);
        Assert.Null(started.AssistantBurstMessageId);
        // Un texto libre en vez de elegir: el bot reenvía el menú una vez, con su recordatorio, y nadie más contesta.
        await InboundAsync(host, visitor, numberId, customer, Text("Quiero consultar"));
        var (reminded, _, remindedMessages) = await CustomerChatAsync(host, tenant, customer);
        var reminderId = Assert.IsType<Guid>(reminded.AssistantTeamMenuOutboxId);
        Assert.NotEqual(menuId, reminderId);
        Assert.Equal(reminderId, reminded.AssistantTeamMenuReminderOutboxId);
        Assert.Null(reminded.AssistantBurstMessageId);
        Assert.Equal("Elegí una opción de la lista para que te atienda el equipo indicado.",
            remindedMessages.Single(message => message.OutboxMessageId == reminderId).Text);
        Assert.Equal(["Ventas", "Horarios"], (await OutboxAsync(host, customer))[^1].ListRows!.Select(row => row.Title));
        await InboundAsync(host, visitor, numberId, customer, Choice("list_reply", salesChoice, "Ventas"));
        var (routed, _, _) = await CustomerChatAsync(host, tenant, customer);
        Assert.Equal(sales, routed.TeamId);
        Assert.Null(routed.AssistantTeamMenuOutboxId);
        Assert.Null(routed.AssistantTeamMenuReminderOutboxId);

        // Una opción que ya no existe cuenta como texto libre; al segundo, el chat deja de esperar sin equipo y lo contesta el
        // principal; una opción elegida después todavía lo pasa a ese equipo.
        var insistent = NewPhone();
        await InboundAsync(host, visitor, numberId, insistent, Text("Hola"));
        await InboundAsync(host, visitor, numberId, insistent, Choice("list_reply", BotButtons.Option(Guid.NewGuid()), "Vieja"));
        var (oldOption, _, _) = await CustomerChatAsync(host, tenant, insistent);
        Assert.NotNull(oldOption.AssistantTeamMenuReminderOutboxId);
        Assert.Equal(oldOption.AssistantTeamMenuReminderOutboxId, oldOption.AssistantTeamMenuOutboxId);
        var help = await InboundAsync(host, visitor, numberId, insistent, Text("Necesito ayuda"));
        var (released, _, releasedMessages) = await CustomerChatAsync(host, tenant, insistent);
        Assert.Null(released.AssistantTeamMenuOutboxId);
        Assert.Null(released.AssistantTeamMenuReminderOutboxId);
        Assert.Null(released.TeamId);
        Assert.Equal(releasedMessages.Single(message => message.Wamid == help).Id, released.AssistantBurstMessageId);
        Assert.Equal(2, (await OutboxAsync(host, insistent)).Count);
        await InboundAsync(host, visitor, numberId, insistent, Choice("list_reply", salesChoice, "Ventas"));
        Assert.Equal(sales, (await CustomerChatAsync(host, tenant, insistent)).Chat.TeamId);

        // Un menú que no salió: el mensaje siguiente lo contesta el principal.
        var unsent = NewPhone();
        await InboundAsync(host, visitor, numberId, unsent, Text("Hola"));
        await FailOutboxAsync(host, Assert.IsType<Guid>((await CustomerChatAsync(host, tenant, unsent)).Chat.AssistantTeamMenuOutboxId));
        var anyone = await InboundAsync(host, visitor, numberId, unsent, Text("¿Hay alguien?"));
        var (answered, _, answeredMessages) = await CustomerChatAsync(host, tenant, unsent);
        Assert.Null(answered.AssistantTeamMenuOutboxId);
        Assert.Equal(answeredMessages.Single(message => message.Wamid == anyone).Id, answered.AssistantBurstMessageId);

        // Y al asentarse la falla en la cola, el «Hola» que pidió el menú ya no espera otro mensaje.
        var settled = NewPhone();
        var hello = await InboundAsync(host, visitor, numberId, settled, Text("Hola"));
        var failedMenu = Assert.IsType<Guid>((await CustomerChatAsync(host, tenant, settled)).Chat.AssistantTeamMenuOutboxId);
        await FailOutboxAsync(host, failedMenu);
        await using (var settlement = host.Services.CreateAsyncScope())
        using (settlement.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenant))
            Assert.True((await settlement.ServiceProvider.GetRequiredService<IOutboxDispatchService>()
                .RecordSettlementAsync("whatsapp", failedMenu, Ct)).IsSuccess);
        var (settledChat, _, settledMessages) = await CustomerChatAsync(host, tenant, settled);
        Assert.Null(settledChat.AssistantTeamMenuOutboxId);
        Assert.Equal(settledMessages.Single(message => message.Wamid == hello).Id, settledChat.AssistantBurstMessageId);

        var general = NewPhone();
        await InboundAsync(host, visitor, numberId, general, Text("Hola"));
        await InboundAsync(host, visitor, numberId, general, Choice("list_reply", hoursChoice, "Horarios"));
        var (unrouted, _, _) = await CustomerChatAsync(host, tenant, general);
        Assert.Null(unrouted.TeamId);
        Assert.Null(unrouted.AssistantTeamMenuOutboxId);

        var employee = NewPhone();
        await OrganizationJourney.AddActiveMemberAsync(factory, tenant, await VerifiedPhoneAccountAsync(employee), Ct);
        await InboundAsync(host, visitor, numberId, employee, Text("Soy del equipo"));
        var db = services.GetRequiredService<ApplicationDbContext>();
        var internalChat = await db.Set<WhatsAppChat>().AsNoTracking().SingleAsync(chat => chat.WaId == employee, Ct);
        Assert.Equal((WhatsAppInbox.Internal, (Guid?)staff), (internalChat.Inbox, internalChat.TeamId));
        Assert.Null(internalChat.AssistantTeamMenuOutboxId);

        // El menú se mostró con varios asistentes; si dan de baja al segundo antes de que elija, su elección vale igual.
        var lateChooser = NewPhone();
        await InboundAsync(host, visitor, numberId, lateChooser, Text("Hola"));
        Assert.NotNull((await CustomerChatAsync(host, tenant, lateChooser)).Chat.AssistantTeamMenuOutboxId);

        var agent = (await reader.GetAsync(second.Id, Ct)).Value;
        Assert.True((await agents.SetActiveAsync(second.Id, false, agent.Version, Ct)).IsSuccess);
        Assert.False(await reader.HasMultipleActiveAsync(Ct));
        await InboundAsync(host, visitor, numberId, lateChooser, Choice("list_reply", salesChoice, "Ventas"));
        var (chosen, _, _) = await CustomerChatAsync(host, tenant, lateChooser);
        Assert.Equal(sales, chosen.TeamId);
        Assert.Null(chosen.AssistantTeamMenuOutboxId);
        var oneAgent = NewPhone();
        await InboundAsync(host, visitor, numberId, oneAgent, Text("Hola"));
        var (withoutMenu, _, messages) = await CustomerChatAsync(host, tenant, oneAgent);
        Assert.Null(withoutMenu.AssistantTeamMenuOutboxId);
        Assert.DoesNotContain(messages, message => message.Direction == WhatsAppMessageDirection.Outbound);
    }

    [Fact]
    public async Task The_bot_starts_with_defaults_keeps_teams_of_each_inbox_and_is_not_visible_to_another_organization()
    {
        await using var host = WhatsAppAttentionJourney.Host(factory, new FakeGraph());
        using var client = WhatsAppAttentionJourney.Client(host);
        var (_, tenant) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, client, Ct);
        var numberId = await ConnectAsync(client);
        var path = $"/api/organization/whatsapp/numbers/{numberId}/bot";

        var initial = await WhatsAppAttentionJourney.JsonAsync(await client.GetAsync(path, Ct), Ct);
        Assert.Equal(0u, initial.GetProperty("version").GetUInt32());
        Assert.Equal("¡Hola! Gracias por escribirnos. En breve te respondemos.", initial.GetProperty("welcome").GetString());
        Assert.Equal("America/Argentina/Buenos_Aires", initial.GetProperty("schedule").GetProperty("timeZoneId").GetString());
        Assert.Equal(5, initial.GetProperty("schedule").GetProperty("days").GetArrayLength());
        Assert.Equal(0, initial.GetProperty("menu").GetArrayLength());

        var (sales, staff) = await TeamsAsync(host, tenant);
        using var wrongInbox = await client.PutAsJsonAsync(path, Bot([Team("Equipo", staff)], 0, staff), Ct);
        Assert.Equal((HttpStatusCode.NotFound, WhatsAppErrors.TeamNotFoundCode), (wrongInbox.StatusCode, await CodeAsync(wrongInbox)));
        using var tooMany = await client.PutAsJsonAsync(path, Bot([.. Enumerable.Range(1, 11).Select(index => Reply("Opción " + index))], 0), Ct);
        Assert.Equal((HttpStatusCode.BadRequest, WhatsAppErrors.BotTooManyOptionsCode), (tooMany.StatusCode, await CodeAsync(tooMany)));

        using var saved = await client.PutAsJsonAsync(path, Bot([Team("Ventas", sales), Reply("Horarios")], 0, staff), Ct);
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        var bot = await WhatsAppAttentionJourney.JsonAsync(saved, Ct);
        Assert.NotEqual(0u, bot.GetProperty("version").GetUInt32());
        Assert.Equal(staff, bot.GetProperty("employeesTeamId").GetGuid());
        Assert.Equal(["Ventas", "Horarios"], bot.GetProperty("menu").EnumerateArray().Select(option => option.GetProperty("label").GetString()));
        using var stale = await client.PutAsJsonAsync(path, Bot([], 0), Ct);
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);

        using var other = WhatsAppAttentionJourney.Client(host);
        await WhatsAppAttentionJourney.OrganizationAsync(factory, host, other, Ct);
        using var foreign = await other.GetAsync(path, Ct);
        Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
        using var foreignUpdate = await other.PutAsJsonAsync(path, Bot([], bot.GetProperty("version").GetUInt32()), Ct);
        Assert.Equal(HttpStatusCode.NotFound, foreignUpdate.StatusCode);
    }

    [Fact]
    public async Task A_customer_gets_the_menu_picks_a_team_answers_promotions_once_and_an_employee_goes_to_its_team()
    {
        await using var host = WhatsAppAttentionJourney.Host(factory, new FakeGraph());
        using var client = WhatsAppAttentionJourney.Client(host);
        var (_, tenant) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, client, Ct);
        var numberId = await ConnectAsync(client);
        var phoneNumberId = await PhoneNumberIdAsync(host, numberId);
        var (sales, staff) = await TeamsAsync(host, tenant);
        using var saved = await client.PutAsJsonAsync($"/api/organization/whatsapp/numbers/{numberId}/bot",
            Bot([Team("Ventas", sales), Reply("Horarios")], 0, staff, askPromotions: true), Ct);
        var salesOption = (await WhatsAppAttentionJourney.JsonAsync(saved, Ct)).GetProperty("menu")[0].GetProperty("id").GetGuid();
        using var anonymous = WhatsAppAttentionJourney.Client(host);
        var customer = NewPhone();

        await InboundAsync(host, anonymous, phoneNumberId, customer, Text("Hola"));
        var menu = Assert.Single(await OutboxAsync(host, customer));
        Assert.Equal("Bienvenidos", menu.Body);
        Assert.Equal("Ver opciones", menu.ListButton);
        Assert.Equal([BotButtons.Option(salesOption), menu.ListRows![1].Id], menu.ListRows.Select(row => row.Id));
        Assert.Equal(["Ventas", "Horarios"], menu.ListRows.Select(row => row.Title));

        await InboundAsync(host, anonymous, phoneNumberId, customer, Choice("list_reply", BotButtons.Option(salesOption), "Ventas"));
        await InboundAsync(host, anonymous, phoneNumberId, customer, Choice("button_reply", BotButtons.PromotionsYes, "Sí"));
        await InboundAsync(host, anonymous, phoneNumberId, customer, Text("Gracias"));
        var (chat, contact, messages) = await CustomerChatAsync(host, tenant, customer);
        Assert.Equal((sales, (Guid?)null), (chat.TeamId, chat.AssigneeUserId));
        Assert.Equal((WhatsAppConsent.Accepted, WhatsAppConsentSource.Bot), (contact.Consent, contact.ConsentSource));
        Assert.NotNull(contact.PromotionsAskedAtUtc);
        // La entrada lleva la hora de Meta (al segundo) y la salida, la del bot: cada sentido se compara en su orden.
        Assert.Equal(["Hola", "Ventas", "Sí", "Gracias"], Texts(messages, WhatsAppMessageDirection.Inbound));
        Assert.Equal(["Bienvenidos", "¿Querés recibir promociones por WhatsApp? Podés darte de baja cuando quieras.",
            "Listo, te vamos a mandar promociones."], Texts(messages, WhatsAppMessageDirection.Outbound));
        Assert.All(messages.Where(message => message.Direction == WhatsAppMessageDirection.Outbound), message => Assert.Null(message.AuthorUserId));
        Assert.Equal(3, (await OutboxAsync(host, customer)).Count);

        var employeePhone = NewPhone();
        await OrganizationJourney.AddActiveMemberAsync(factory, tenant, await VerifiedPhoneAccountAsync(employeePhone), Ct);
        await InboundAsync(host, anonymous, phoneNumberId, employeePhone, Text("Soy del equipo"));
        await using var scope = host.Services.CreateAsyncScope();
        using var tenantScope = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenant);
        var internalChat = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<WhatsAppChat>().AsNoTracking()
            .SingleAsync(value => value.WaId == employeePhone, Ct);
        Assert.Equal((WhatsAppInbox.Internal, (Guid?)staff), (internalChat.Inbox, internalChat.TeamId));
        Assert.Empty(await OutboxAsync(host, employeePhone));
    }

    [Fact]
    public async Task Without_payment_past_the_free_quota_the_bot_sends_nothing_but_still_records_the_team_and_the_consent()
    {
        await using var host = WhatsAppAttentionJourney.Host(factory, new FakeGraph { HasPayment = false });
        using var client = WhatsAppAttentionJourney.Client(host);
        var (_, tenant) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, client, Ct);
        var numberId = await ConnectAsync(client);
        var phoneNumberId = await PhoneNumberIdAsync(host, numberId);
        var (sales, _) = await TeamsAsync(host, tenant);
        using var saved = await client.PutAsJsonAsync($"/api/organization/whatsapp/numbers/{numberId}/bot",
            Bot([Team("Ventas", sales)], 0, askPromotions: true), Ct);
        var salesOption = (await WhatsAppAttentionJourney.JsonAsync(saved, Ct)).GetProperty("menu")[0].GetProperty("id").GetGuid();
        await WhatsAppAttentionJourney.SpendFreeServiceQuotaAsync(host.Services, numberId, Ct);
        using var anonymous = WhatsAppAttentionJourney.Client(host);
        var customer = NewPhone();

        // D1: el número no puede mandar nada, pero el pase al equipo y la respuesta a promociones quedan registrados.
        await InboundAsync(host, anonymous, phoneNumberId, customer, Text("Hola"));
        await InboundAsync(host, anonymous, phoneNumberId, customer, Choice("list_reply", BotButtons.Option(salesOption), "Ventas"));
        var (routed, asked, _) = await CustomerChatAsync(host, tenant, customer);
        Assert.Equal(sales, routed.TeamId);
        // La pregunta por promociones no salió: no queda como hecha y va la próxima vez que pueda mandar.
        Assert.Null(asked.PromotionsAskedAtUtc);

        await InboundAsync(host, anonymous, phoneNumberId, customer, Choice("button_reply", BotButtons.PromotionsNo, "No"));
        var (_, contact, messages) = await CustomerChatAsync(host, tenant, customer);
        Assert.Equal((WhatsAppConsent.Declined, WhatsAppConsentSource.Bot), (contact.Consent, contact.ConsentSource));
        Assert.DoesNotContain(messages, message => message.Direction == WhatsAppMessageDirection.Outbound);
        Assert.Empty(await OutboxAsync(host, customer));
    }

    /// <summary>
    /// KAN-52: Meta no garantiza el orden. El «Sí» a promociones que el cliente tocó antes de escribir «STOP», pero que llega
    /// después, no pisa la baja ni manda el texto de aceptadas.
    /// </summary>
    [Fact]
    public async Task A_promotions_answer_written_before_a_stop_that_arrives_first_keeps_the_opt_out_and_sends_nothing()
    {
        await using var host = WhatsAppAttentionJourney.Host(factory, new FakeGraph());
        using var client = WhatsAppAttentionJourney.Client(host);
        var (_, tenant) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, client, Ct);
        var numberId = await ConnectAsync(client);
        var phoneNumberId = await PhoneNumberIdAsync(host, numberId);
        var (sales, _) = await TeamsAsync(host, tenant);
        using var saved = await client.PutAsJsonAsync($"/api/organization/whatsapp/numbers/{numberId}/bot",
            Bot([Team("Ventas", sales)], 0, askPromotions: true), Ct);
        var salesOption = (await WhatsAppAttentionJourney.JsonAsync(saved, Ct)).GetProperty("menu")[0].GetProperty("id").GetGuid();
        using var anonymous = WhatsAppAttentionJourney.Client(host);
        var customer = NewPhone();
        var now = TimeProvider.System.GetUtcNow();

        await InboundAsync(host, anonymous, phoneNumberId, customer, Text("Hola"), now.AddMinutes(-2));
        await InboundAsync(host, anonymous, phoneNumberId, customer, Choice("list_reply", BotButtons.Option(salesOption), "Ventas"), now.AddMinutes(-1));
        // Toca «Sí» y enseguida escribe «STOP», pero el «STOP» llega primero.
        await InboundAsync(host, anonymous, phoneNumberId, customer, Text("STOP"), now);
        await InboundAsync(host, anonymous, phoneNumberId, customer, Choice("button_reply", BotButtons.PromotionsYes, "Sí"), now.AddSeconds(-30));

        var (_, contact, messages) = await CustomerChatAsync(host, tenant, customer);
        Assert.Equal((WhatsAppConsent.Unsubscribed, WhatsAppConsentSource.Unsubscribe), (contact.Consent, contact.ConsentSource));
        const string unsubscribed = "Listo, no te vamos a mandar más promociones. Si querés volver a recibirlas, avisanos por acá.";
        Assert.Equal(["Bienvenidos", "¿Querés recibir promociones por WhatsApp? Podés darte de baja cuando quieras.", unsubscribed],
            Texts(messages, WhatsAppMessageDirection.Outbound));
        Assert.Equal(unsubscribed, (await OutboxAsync(host, customer))[^1].Body);
    }

    [Fact]
    public async Task Out_of_hours_the_customer_gets_that_text_and_after_24_hours_the_bot_stays_silent()
    {
        await using var host = WhatsAppAttentionJourney.Host(factory, new FakeGraph());
        using var client = WhatsAppAttentionJourney.Client(host);
        await WhatsAppAttentionJourney.OrganizationAsync(factory, host, client, Ct);
        var numberId = await ConnectAsync(client);
        var phoneNumberId = await PhoneNumberIdAsync(host, numberId);
        using var saved = await client.PutAsJsonAsync($"/api/organization/whatsapp/numbers/{numberId}/bot", Bot([], 0, days: []), Ct);
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        using var anonymous = WhatsAppAttentionJourney.Client(host);

        var customer = NewPhone();
        await InboundAsync(host, anonymous, phoneNumberId, customer, Text("Hola"));
        Assert.Equal("Estamos cerrados", Assert.Single(await OutboxAsync(host, customer)).Body);

        var late = NewPhone();
        await InboundAsync(host, anonymous, phoneNumberId, late, Text("Hola"), TimeProvider.System.GetUtcNow().AddHours(-25));
        Assert.Empty(await OutboxAsync(host, late));
    }

    [Fact]
    public async Task Saving_bot_waiting_on_team_deletion_returns_team_not_found()
    {
        var deletedTeamId = Guid.Empty;
        var hold = new CommitHold(context => deletedTeamId != Guid.Empty && context.ChangeTracker.Entries<AuditEntry>()
            .Any(entry => entry.Entity.Action == AuditAction.Deleted
                && entry.Entity.EntityType == nameof(WhatsAppTeam)
                && entry.Entity.EntityId == deletedTeamId));
        await using var baseHost = WhatsAppAttentionJourney.Host(factory, new FakeGraph());
        await using var host = baseHost.WithWebHostBuilder(hold.Install);
        using var client = WhatsAppAttentionJourney.Client(host);
        await WhatsAppAttentionJourney.OrganizationAsync(factory, host, client, Ct);
        var numberId = await ConnectAsync(client);

        using var createdTeam = await WhatsAppAttentionJourney.PostAsync(client, "/api/organization/whatsapp/teams",
            new { name = "Ventas bot", inbox = "Customers", memberIds = Array.Empty<Guid>() }, Ct);
        Assert.Equal(HttpStatusCode.Created, createdTeam.StatusCode);
        var teamJson = await WhatsAppAttentionJourney.JsonAsync(createdTeam, Ct);
        deletedTeamId = teamJson.GetProperty("id").GetGuid();
        var teamVersion = teamJson.GetProperty("version").GetUInt32();

        var (deleted, saved) = await hold.RaceAsync(host.Services,
            () => client.DeleteAsync($"/api/organization/whatsapp/teams/{deletedTeamId}?version={teamVersion}", Ct),
            () => client.PutAsJsonAsync($"/api/organization/whatsapp/numbers/{numberId}/bot",
                Bot([Team("Ventas", deletedTeamId)], 0), Ct),
            Ct);

        Assert.True(hold.SecondWaited, "El guardado del bot no esperó el lock consultivo del equipo durante su baja.");
        using (var deleteResponse = await deleted) Assert.Equal(HttpStatusCode.NoContent, deleteResponse.StatusCode);
        using (var saveResponse = await saved)
        {
            Assert.Equal(HttpStatusCode.NotFound, saveResponse.StatusCode);
            Assert.Equal(WhatsAppErrors.TeamNotFoundCode, await CodeAsync(saveResponse));
        }

        var currentBot = await WhatsAppAttentionJourney.JsonAsync(
            await client.GetAsync($"/api/organization/whatsapp/numbers/{numberId}/bot", Ct), Ct);
        Assert.Equal(0, currentBot.GetProperty("menu").GetArrayLength());
    }

    [Fact]
    public async Task Inbound_routing_waiting_on_team_deletion_does_not_route_to_deleted_team()
    {
        var deletedTeamId = Guid.Empty;
        var hold = new CommitHold(context => deletedTeamId != Guid.Empty && context.ChangeTracker.Entries<AuditEntry>()
            .Any(entry => entry.Entity.Action == AuditAction.Deleted
                && entry.Entity.EntityType == nameof(WhatsAppTeam)
                && entry.Entity.EntityId == deletedTeamId));
        await using var baseHost = WhatsAppAttentionJourney.Host(factory, new FakeGraph());
        await using var host = baseHost.WithWebHostBuilder(hold.Install);
        using var client = WhatsAppAttentionJourney.Client(host);
        var (_, tenant) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, client, Ct);
        var numberId = await ConnectAsync(client);
        var phoneNumberId = await PhoneNumberIdAsync(host, numberId);

        using var createdTeam = await WhatsAppAttentionJourney.PostAsync(client, "/api/organization/whatsapp/teams",
            new { name = "Ventas ingreso", inbox = "Customers", memberIds = Array.Empty<Guid>() }, Ct);
        Assert.Equal(HttpStatusCode.Created, createdTeam.StatusCode);
        var teamJson = await WhatsAppAttentionJourney.JsonAsync(createdTeam, Ct);
        deletedTeamId = teamJson.GetProperty("id").GetGuid();
        var teamVersion = teamJson.GetProperty("version").GetUInt32();

        using var savedBot = await client.PutAsJsonAsync($"/api/organization/whatsapp/numbers/{numberId}/bot",
            Bot([Team("Ventas", deletedTeamId)], 0), Ct);
        Assert.Equal(HttpStatusCode.OK, savedBot.StatusCode);
        var salesOption = (await WhatsAppAttentionJourney.JsonAsync(savedBot, Ct)).GetProperty("menu")[0].GetProperty("id").GetGuid();

        using var anonymous = WhatsAppAttentionJourney.Client(host);
        var customer = NewPhone();
        await InboundAsync(host, anonymous, phoneNumberId, customer, Text("Hola"));

        var choiceWamid = string.Empty;
        var (deleted, inbound) = await hold.RaceAsync<int>(host.Services,
            async () =>
            {
                using var response = await client.DeleteAsync($"/api/organization/whatsapp/teams/{deletedTeamId}?version={teamVersion}", Ct);
                return (int)response.StatusCode;
            },
            async () =>
            {
                choiceWamid = await InboundAsync(host, anonymous, phoneNumberId, customer,
                    Choice("list_reply", BotButtons.Option(salesOption), "Ventas"));
                return 200;
            },
            Ct);

        Assert.True(hold.SecondWaited, "El enrutamiento del bot no esperó el lock consultivo del equipo durante su baja.");
        Assert.Equal((int)HttpStatusCode.NoContent, await deleted);
        Assert.Equal(200, await inbound);
        // El procesador anota una falla con FailAsync y no tira: la elección tiene que haber quedado procesada (KAN-313).
        var choice = await InboundMessageAsync(host, tenant, choiceWamid);
        Assert.Equal(WhatsAppMessageStatus.Processed, choice.Status);
        Assert.NotNull(choice.ProcessedAtUtc);
        Assert.Null(choice.FailureReason);
        var (chat, _, _) = await CustomerChatAsync(host, tenant, customer);
        Assert.Null(chat.TeamId);
    }

    private static IEnumerable<string?> Texts(IEnumerable<WhatsAppChatMessage> messages, WhatsAppMessageDirection direction) =>
        messages.Where(message => message.Direction == direction).Select(message => message.Text);

    private static object Bot(object[] menu, uint version, Guid? employeesTeamId = null, bool askPromotions = false, object[]? days = null) => new
    {
        welcome = "Bienvenidos",
        outOfHours = "Estamos cerrados",
        schedule = new
        {
            timeZoneId = "America/Argentina/Buenos_Aires",
            days = days ?? [.. Enum.GetValues<DayOfWeek>().Select(day => (object)new { day = day.ToString(), from = "00:00:00", to = "23:59:59" })],
        },
        menu,
        askPromotions,
        offerAccountLink = false,
        employeesTeamId,
        version,
    };

    private static object Team(string label, Guid teamId) => new { label, action = "Team", teamId };
    private static object Reply(string label) => new { label, action = "Reply", reply = "Abrimos de 9 a 18" };

    private static async Task<string?> CodeAsync(HttpResponseMessage response) =>
        (await WhatsAppAttentionJourney.JsonAsync(response, Ct)).GetProperty("code").GetString();

    private static async Task<Guid> ConnectAsync(HttpClient client)
    {
        using var connected = await WhatsAppAttentionJourney.ConnectAsync(client, WhatsAppAttentionJourney.NewNumberId(), Ct);
        Assert.Equal(HttpStatusCode.Created, connected.StatusCode);
        return (await WhatsAppAttentionJourney.JsonAsync(connected, Ct)).GetProperty("id").GetGuid();
    }

    private static async Task<string> PhoneNumberIdAsync(WebApplicationFactory<Program> host, Guid numberId)
    {
        await using var scope = host.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<WhatsAppChannel>().AsNoTracking()
            .Where(value => value.Id == numberId).Select(value => value.PhoneNumberId).SingleAsync(Ct);
    }

    /// <summary>Un equipo de Clientes y uno de Internos; los equipos se administran en B4.</summary>
    private static async Task<(Guid Sales, Guid Staff)> TeamsAsync(WebApplicationFactory<Program> host, Guid tenantId)
    {
        var sales = WhatsAppTeam.Create("Ventas", WhatsAppInbox.Customers, null, []);
        var staff = WhatsAppTeam.Create("Equipo", WhatsAppInbox.Internal, null, []);
        await using var scope = host.Services.CreateAsyncScope();
        using var tenantScope = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            db.Set<WhatsAppTeam>().AddRange(sales, staff);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        return (sales.Id, staff.Id);
    }

    private static async Task<string> InboundAsync(WebApplicationFactory<Program> host, HttpClient client, string phoneNumberId, string from,
        object content, DateTimeOffset? at = null)
    {
        var wamid = "wamid.bot." + Guid.NewGuid().ToString("N");
        var body = JsonSerializer.Serialize(new
        {
            @object = "whatsapp_business_account",
            entry = new[] { new { id = "waba-" + phoneNumberId, changes = new[] { new { field = "messages", value = new
            {
                messaging_product = "whatsapp",
                metadata = new { display_phone_number = "5491100000000", phone_number_id = phoneNumberId },
                messages = new[] { Merge(new Dictionary<string, object>
                {
                    ["from"] = from.TrimStart('+'), ["id"] = wamid,
                    ["timestamp"] = (at ?? TimeProvider.System.GetUtcNow()).ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture),
                }, content) },
            } } } } },
        });
        using var received = await WhatsAppAttentionJourney.WebhookAsync(client, body, Ct);
        Assert.Equal(HttpStatusCode.OK, received.StatusCode);
        await host.Services.GetRequiredService<IWhatsAppInboundDrain>().ProcessPendingAsync(Ct);
        return wamid;
    }

    private static async Task<WhatsAppMessage> InboundMessageAsync(WebApplicationFactory<Program> host, Guid tenantId, string wamid)
    {
        await using var scope = host.Services.CreateAsyncScope();
        using var tenantScope = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        return await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<WhatsAppMessage>().AsNoTracking()
            .SingleAsync(value => value.Wamid == wamid, Ct);
    }

    /// <summary>
    /// El envío quedó fallido sin más intentos. Sin lease ni próximo intento, una entrega en curso ya no lo pisa ni se vuelve a
    /// tomar.
    /// </summary>
    private static async Task FailOutboxAsync(WebApplicationFactory<Program> host, Guid outboxId)
    {
        await using var scope = host.Services.CreateAsyncScope();
        await using var connection = new NpgsqlConnection(scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Database.GetConnectionString());
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand("""
            UPDATE platform."OutboxMessages" SET "Status" = 'Failed', "LastErrorCode" = 'WhatsApp.Send.Undeliverable',
                "NextAttemptAtUtc" = NULL, "LeaseId" = NULL, "LeaseExpiresAtUtc" = NULL
            WHERE "Id" = @id
            """, connection);
        command.Parameters.AddWithValue("id", outboxId);
        Assert.Equal(1, await command.ExecuteNonQueryAsync(Ct));
    }

    private static Dictionary<string, object> Merge(Dictionary<string, object> message, object content)
    {
        foreach (var property in JsonSerializer.SerializeToElement(content).EnumerateObject()) message[property.Name] = property.Value;
        return message;
    }

    private static object Text(string body) => new { type = "text", text = new { body } };

    private static object Choice(string kind, string id, string title) => kind == "list_reply"
        ? new { type = "interactive", interactive = (object)new { type = kind, list_reply = new { id, title } } }
        : new { type = "interactive", interactive = (object)new { type = kind, button_reply = new { id, title } } };

    /// <summary>Lo que el bot dejó en la cola para ese número, descifrado (solo en la prueba).</summary>
    private static async Task<IReadOnlyList<WhatsAppOutboundMessage>> OutboxAsync(WebApplicationFactory<Program> host, string to)
    {
        await using var scope = host.Services.CreateAsyncScope();
        var protector = scope.ServiceProvider.GetRequiredService<IPayloadProtector>();
        var rows = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().OutboxMessages.AsNoTracking()
            .Where(value => value.Channel == "whatsapp").OrderBy(value => value.CreatedAtUtc).ThenBy(value => value.Id).ToArrayAsync(Ct);
        return [.. rows.Select(row => Read(protector, row.EncryptedPayload)).OfType<WhatsAppOutboundMessage>().Where(message => message.To == to)];
    }

    /// <summary>La base es compartida y cada host tiene sus claves: lo que cifró otro host no es de esta prueba.</summary>
    private static WhatsAppOutboundMessage? Read(IPayloadProtector protector, string payload)
    {
        try { return JsonSerializer.Deserialize<WhatsAppOutboundMessage>(protector.Unprotect(payload)); }
        catch (System.Security.Cryptography.CryptographicException) { return null; }
    }

    private static async Task<(WhatsAppChat Chat, WhatsAppCustomer Contact, IReadOnlyList<WhatsAppChatMessage> Messages)> CustomerChatAsync(
        WebApplicationFactory<Program> host, Guid tenantId, string waId)
    {
        await using var scope = host.Services.CreateAsyncScope();
        using var tenantScope = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var chat = await db.Set<WhatsAppChat>().AsNoTracking().SingleAsync(value => value.WaId == waId, Ct);
        var contact = await db.Set<WhatsAppCustomer>().AsNoTracking().SingleAsync(value => value.WaId == waId, Ct);
        var messages = await db.Set<WhatsAppChatMessage>().AsNoTracking().Where(value => value.ChatId == chat.Id)
            .OrderBy(value => value.CreatedAtUtc).ThenBy(value => value.Id).ToArrayAsync(Ct);
        return (chat, contact, messages);
    }

    private async Task<Guid> VerifiedPhoneAccountAsync(string phone)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var user = Guid.Empty;
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            user = (await scope.ServiceProvider.GetRequiredService<IUserRepository>().CreateAsync("Empleada", "es-AR", "America/Argentina/Buenos_Aires", ct)).Id;
            var method = LoginMethod.CreatePhone(user, PhoneNumber.Create(phone).Value);
            method.Verify(scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime);
            scope.ServiceProvider.GetRequiredService<ILoginMethodRepository>().Add(method);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        return user;
    }

    private static string NewPhone() => "+54911" + System.Security.Cryptography.RandomNumberGenerator.GetInt32(30_000_000, 59_999_999)
        .ToString(System.Globalization.CultureInfo.InvariantCulture);
}

using System.Globalization;
using System.Net;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.WhatsAppBrowser;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>Recorre la entrada de WhatsApp, la ráfaga y la selección firmada por el webhook con servicios externos simulados.</summary>
[Collection(ManualJobsGroup.Name)]
public sealed class WhatsAppResponseMenuTests(ManualJobsFixture fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private const string General = "Puedo ayudarte a cargar un gasto o consultar uno anterior.";
    private const string Unknown = "No tengo el precio del envío a Salta. Puedo ayudarte con las zonas de entrega y los horarios.";
    private const string Topic = "Envío a Salta";

    public enum Example
    {
        Greeting, Hours, Form, Missing, Request, AskPerson, MenuPerson, Revoked, Takeover, Foreign,
        Monthly, Failure, Retry, Exhausted, Abandoned, Expired, Default, Rollback, RevokedRollback,
        Exact, KnowledgeChanged, Multiple,
    }

    [Theory]
    [InlineData(Example.Greeting)]
    [InlineData(Example.Hours)]
    [InlineData(Example.Form)]
    [InlineData(Example.Missing)]
    [InlineData(Example.Request)]
    [InlineData(Example.AskPerson)]
    [InlineData(Example.MenuPerson)]
    [InlineData(Example.Revoked)]
    [InlineData(Example.Takeover)]
    [InlineData(Example.KnowledgeChanged)]
    [InlineData(Example.Exact)]
    [InlineData(Example.Foreign)]
    public Task Response_offers_a_single_menu_and_only_the_selected_action_runs(Example example) => ExerciseAsync(example);

    [Theory]
    [InlineData(Example.Monthly)]
    [InlineData(Example.Failure)]
    [InlineData(Example.Retry)]
    [InlineData(Example.Exhausted)]
    [InlineData(Example.Abandoned)]
    [InlineData(Example.Expired)]
    public Task Recovery_keeps_the_conversation_in_assistant_mode(Example example) => ExerciseAsync(example);

    [Theory]
    [InlineData(Example.Default)]
    [InlineData(Example.Rollback)]
    [InlineData(Example.RevokedRollback)]
    public Task The_reader_accepts_pending_choices_without_emitting_new_menus(Example example) => ExerciseAsync(example);

    public enum Change { None, Knowledge, Permission, AfterFirst }

    [Theory]
    [InlineData(false, Change.None)]
    [InlineData(true, Change.None)]
    [InlineData(false, Change.Knowledge)]
    [InlineData(true, Change.Knowledge)]
    [InlineData(false, Change.Permission)]
    [InlineData(true, Change.Permission)]
    [InlineData(false, Change.AfterFirst)]
    [InlineData(true, Change.AfterFirst)]
    public Task Each_answer_is_revalidated_and_only_the_last_one_offers_the_menu(bool enabled, Change change) =>
        ExerciseAsync(Example.Multiple, enabled, change);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task A_configured_reply_requires_permission_even_without_buttons(bool enabled) =>
        ExerciseAsync(Example.Exact, enabled, Change.Permission);

    private async Task ExerciseAsync(Example example, bool enabled = true, Change change = Change.None)
    {
        var model = new MenuAgent(example);
        await using var graph = WhatsAppFormSendTests.CreateHost(fixture.Factory, new FakeGraph(),
            new WhatsAppFormSendTests.PublishingFakeFlowClient(), cloud: new WhatsAppFormSendTests.CapturingCloudHandler());
        void ConfigureAgent(IServiceCollection services)
        {
            services.AddSingleton<IConversationAgent>(model);
            services.AddSingleton<IConversationAgentReader>(model);
        }
        await using var host = graph.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            ConfigureAgent(services);
            if (enabled && example != Example.Default) RecorridoWhatsAppModule.EnableMenu(services);
        }));
        using var owner = WhatsAppAttentionJourney.Client(host);
        using var visitor = WhatsAppAttentionJourney.Client(host);
        var (_, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(fixture.Factory, host, owner, Ct);
        var number = WhatsAppAttentionJourney.NewNumberId();
        var phone = WhatsAppAttentionJourney.NewPhone();
        await WhatsAppAssistantTurnTests.EnableAssistantAsync(host.Services, tenantId);
        var list = example is Example.Form or Example.Hours or Example.MenuPerson or Example.Revoked or Example.Foreign or Example.Rollback or Example.RevokedRollback;
        if (list) await FormsTestData.EnableAsync(fixture.Factory, tenantId);
        using var connected = await WhatsAppAttentionJourney.ConnectAsync(owner, number, Ct);
        Assert.Equal(HttpStatusCode.Created, connected.StatusCode);
        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var db = services.GetRequiredService<ApplicationDbContext>();
        var channelId = await db.Set<WhatsAppChannel>().Where(row => row.PhoneNumberId == number).Select(row => row.Id).SingleAsync(Ct);
        await ConfigureAsync(services, db, channelId);
        Guid? formId = null;
        if (list)
        {
            formId = await PublishAsync(owner, host.Services, services, db, "Gastos", "GAS", "Customers");
            await PublishAsync(owner, host.Services, services, db, "Privado", "PRI", "Employees");
        }

        var input = example switch
        {
            Example.Greeting or Example.Rollback or Example.Default => "Hola",
            Example.Request => "Quiero hablar con una persona.",
            Example.Multiple => "¿Abren el sábado? ¿Cuánto vendimos?",
            Example.Missing or Example.Monthly or Example.Failure => "¿Cuánto cuesta el envío a Salta?",
            _ => "Tengo una consulta.",
        };
        await WhatsAppAttentionJourney.ReceiveAsync(host, visitor, number, phone, input, Ct);
        var chat = await db.Set<WhatsAppChat>().AsNoTracking().SingleAsync(row => row.WaId == phone, Ct);
        var job = new RunWhatsAppAssistantTurn(tenantId, chat.Id, Assert.IsType<Guid>(chat.AssistantBurstMessageId),
            Assert.IsType<DateTime>(chat.TurnDueAtUtc));
        var decisions = db.Set<WhatsAppAssistantAction>().AsNoTracking().Where(row => row.ChatId == chat.Id);
        var chats = db.Set<WhatsAppChat>().AsNoTracking().Where(row => row.Id == chat.Id);
        if (example == Example.Retry)
        {
            // El motor todavía tiene el turno en curso. El reintento debe recuperar la misma ráfaga al quedar lista.
            await Assert.ThrowsAsync<InvalidOperationException>(() => ConsumeAsync(host.Services, job, example));
            Assert.Equal(job.MessageId, (await chats.SingleAsync(Ct)).AssistantBurstMessageId);
            Assert.False(await decisions.AnyAsync(Ct));
        }
        await ConsumeAsync(host.Services, job, example);
        await ConsumeAsync(host.Services, job, example);
        var expectedCalls = example switch
        {
            Example.Greeting or Example.Request or Example.Abandoned or Example.Exhausted or Example.Default or Example.Rollback => 0,
            Example.Retry => 2,
            _ => 1,
        };
        Assert.Equal(expectedCalls, model.Calls);
        var current = await chats.SingleAsync(Ct);
        Assert.Null(current.AssistantBurstMessageId);
        if (example == Example.Multiple)
        {
            Assert.Equal(WhatsAppAttentionMode.Assistant, current.AttentionMode);
            var ordered = await decisions.OrderBy(item => item.Position).ToArrayAsync(Ct);
            Assert.Equal(2, ordered.Length);
            var ids = ordered.Select(item => Assert.IsType<Guid>(item.OutboxMessageId)).ToArray();
            var hours = await ReadAsync(services, db, ids[0]);
            var sales = await ReadAsync(services, db, ids[1]);
            Assert.Equal("Abrimos los sábados de 9 a 13.", hours.Body);
            Assert.Equal("No tengo el dato de ventas.", sales.Body);
            Assert.Null(hours.ReplyButtons);
            model.ChangeKnowledge = change == Change.Knowledge;
            model.RevokeAnswers = change == Change.Permission;
            var firstAllowed = await BeginAsync(host.Services, tenantId, channelId, ids[0], hours);
            if (change == Change.AfterFirst) model.ChangeKnowledge = true;
            var lastAllowed = await BeginAsync(host.Services, tenantId, channelId, ids[1], sales);
            Assert.Equal((change is Change.None or Change.AfterFirst, change == Change.None), (firstAllowed, lastAllowed));
            if (enabled)
                Assert.Collection(sales.ReplyButtons!, menu => Assert.Equal("Ver menú", menu.Title),
                    person => Assert.Equal("Pedir una persona", person.Title));
            else Assert.Null(sales.ReplyButtons);
            return;
        }
        var first = await decisions.SingleAsync(Ct);
        var outbound = db.Set<WhatsAppChatMessage>().AsNoTracking().Where(row => row.ChatId == chat.Id && row.OutboxMessageId != null);
        Assert.Equal(first.MessageId, (await outbound.SingleAsync(Ct)).Id);
        if (example == Example.Request)
        {
            Assert.Equal(WhatsAppNeedsPersonReason.RequestedPerson, current.NeedsPersonReason);
            Assert.Equal(WhatsAppAttentionMode.Person, current.AttentionMode);
            Assert.Equal(nameof(ConversationActionKind.Handoff), first.Kind);
            var confirmation = await ReadAsync(services, db, Assert.IsType<Guid>(first.OutboxMessageId));
            Assert.Contains("Te paso con una persona", confirmation.Body);
            Assert.Null(confirmation.ReplyButtons);
            return;
        }

        Assert.Equal(WhatsAppAttentionMode.Assistant, current.AttentionMode);
        Assert.Null(current.NeedsPersonAtUtc);
        var firstId = Assert.IsType<Guid>(first.OutboxMessageId);
        var reply = await ReadAsync(services, db, firstId);
        Assert.True(reply.AssistantManaged);
        Assert.Null(reply.ListRows);
        if (example == Example.Exact && change == Change.Permission)
        {
            Assert.Equal("Respuesta configurada", reply.Body);
            model.RevokeAnswers = true;
            Assert.False(await BeginAsync(host.Services, tenantId, channelId, firstId, reply));
            return;
        }
        if (example == Example.Default)
        {
            Assert.Null(reply.ReplyButtons);
            Assert.False(string.IsNullOrWhiteSpace(reply.Body));
            Assert.True(await BeginAsync(host.Services, tenantId, channelId, firstId, reply));
            return;
        }
        Assert.Collection(reply.ReplyButtons!, menu => Assert.Equal("Ver menú", menu.Title),
            person => Assert.Equal("Pedir una persona", person.Title));
        Assert.False(string.IsNullOrWhiteSpace(reply.Body));
        if (example == Example.Monthly)
        {
            Assert.Contains("Ahora no puedo responder", reply.Body);
            foreach (var forbidden in new[] { "tope", "presupuesto", "límite", "cuota", "MonthlyLimit" })
                Assert.DoesNotContain(forbidden, reply.Body, StringComparison.OrdinalIgnoreCase);
        }
        else if (example is Example.Failure or Example.Exhausted or Example.Abandoned)
            Assert.Contains("No pude consultar", reply.Body);
        else if (example == Example.Missing)
        {
            Assert.Equal(Unknown, reply.Body);
            Assert.Equal(1, (await db.Set<WhatsAppUnansweredTopic>().AsNoTracking().SingleAsync(row => row.Topic == Topic, Ct)).Questions);
        }
        else if (example == Example.Exact) Assert.Equal("Respuesta configurada", reply.Body);
        else if (example is not (Example.Greeting or Example.Rollback)) Assert.Equal(General, reply.Body);

        if (example == Example.Expired)
        {
            var dispatch = services.GetRequiredService<IOutboxDispatchService>();
            var now = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
            Assert.True((await dispatch.RecordExpiredAsync("whatsapp", firstId, now, Ct)).IsSuccess);
            Assert.True((await dispatch.RecordExpiredAsync("whatsapp", firstId, now, Ct)).IsSuccess);
            Assert.Equal(WhatsAppAttentionMode.Assistant, (await chats.SingleAsync(Ct)).AttentionMode);
            Assert.Equal(1, await decisions.CountAsync(Ct));
            return;
        }

        if (example == Example.Takeover) await TakeAsync(services, chat.Id);
        if (example == Example.KnowledgeChanged) model.ChangeKnowledge = true;
        if (list) await DeliverAsync(firstId);
        else Assert.Equal(example is not (Example.Takeover or Example.KnowledgeChanged),
            await BeginAsync(host.Services, tenantId, channelId, firstId, reply));
        var receiver = host.Services;
        var client = visitor;
        if (example == Example.AskPerson)
        {
            await ClickAsync(reply.ReplyButtons![1]);
            var handed = await chats.SingleAsync(Ct);
            Assert.Equal(WhatsAppNeedsPersonReason.RequestedPerson, handed.NeedsPersonReason);
            Assert.Equal(WhatsAppAttentionMode.Person, handed.AttentionMode);
            Assert.Equal(expectedCalls, model.Calls);
            return;
        }
        if (!list) return;

        // Al volver atrás puede quedar pendiente el botón inicial o una fila ya enviada.
        await using var reader = example is Example.Rollback or Example.RevokedRollback
            ? graph.WithWebHostBuilder(builder => builder.ConfigureTestServices(ConfigureAgent)) : null;
        using var readerClient = reader is null ? null : WhatsAppAttentionJourney.Client(reader);
        if (reader is not null)
        {
            var attachment = new PrepareWhatsAppFormDocument(tenantId, Guid.NewGuid(), Guid.NewGuid());
            Assert.False(host.Services.GetRequiredService<Predicate<PrepareWhatsAppFormDocument>>()(attachment));
            Assert.False(reader.Services.GetRequiredService<Predicate<PrepareWhatsAppFormDocument>>()(attachment));
        }
        if (example == Example.RevokedRollback)
        {
            receiver = reader!.Services;
            client = readerClient!;
        }
        var open = reply.ReplyButtons![0];
        await ClickAsync(example == Example.Hours ? open with { Title = "BAJA" } : open);
        if (example == Example.Hours)
        {
            // La etiqueta que devuelve el proveedor no es una orden de baja de promociones.
            var customer = await db.Set<WhatsAppCustomer>().AsNoTracking().SingleAsync(row => row.Id == chat.CustomerId, Ct);
            Assert.Equal(WhatsAppConsent.NoAnswer, customer.Consent);
            Assert.Equal(0, (await decisions.SingleAsync(row => row.Id == first.Id, Ct)).SelectedButtonPosition);
        }
        await ClickAsync(open);
        var menuAction = await decisions.SingleAsync(row => row.Id != first.Id, Ct);
        var menuId = Assert.IsType<Guid>(menuAction.OutboxMessageId);
        var outgoing = await ReadAsync(services, db, menuId);
        Assert.Null(outgoing.ReplyButtons);
        Assert.False(string.IsNullOrWhiteSpace(outgoing.ListButton));
        Assert.Collection(outgoing.ListRows!,
            row => Assert.Contains("Horarios", row.Title),
            row => Assert.Contains("Gastos", row.Title),
            row => Assert.Contains("Hablar con una persona", row.Title));
        Assert.All(outgoing.ListRows!, row => Assert.InRange(row.Title.Length, 1, WhatsAppOutboundMessage.MaxListRowTitle));
        await DeliverAsync(menuId);
        var choice = outgoing.ListRows![example is Example.Hours or Example.Rollback ? 0 : example == Example.MenuPerson ? 2 : 1];
        // La selección ya emitida llega a otra copia con la configuración de reversión predeterminada.
        if (example == Example.Rollback)
        {
            receiver = reader!.Services;
            client = readerClient!;
        }
        if (example is Example.Revoked or Example.RevokedRollback)
        {
            using var removed = await owner.PostAsync($"{FormsTestData.Forms}/{formId}/deactivation", null, Ct);
            Assert.Equal(HttpStatusCode.OK, removed.StatusCode);
        }
        if (example == Example.Foreign)
        {
            using var another = WhatsAppAttentionJourney.Client(host);
            var (_, otherTenant) = await WhatsAppAttentionJourney.OrganizationAsync(fixture.Factory, host, another, Ct);
            await WhatsAppAssistantTurnTests.EnableAssistantAsync(host.Services, otherTenant);
            var otherNumber = WhatsAppAttentionJourney.NewNumberId();
            using var link = await WhatsAppAttentionJourney.ConnectAsync(another, otherNumber, Ct);
            Assert.Equal(HttpStatusCode.Created, link.StatusCode);
            await using var other = host.Services.CreateAsyncScope();
            using var entered = other.ServiceProvider.GetRequiredService<ITenantScope>().Enter(otherTenant);
            var foreignDb = other.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var otherChannel = await foreignDb.Set<WhatsAppChannel>().Where(row => row.PhoneNumberId == otherNumber).Select(row => row.Id).SingleAsync(Ct);
            await ConfigureAsync(other.ServiceProvider, foreignDb, otherChannel);
            await ClickAsync(choice, true, otherNumber);
            Assert.False(await foreignDb.Set<WhatsAppAssistantAction>().AnyAsync(Ct));
            Assert.Null((await foreignDb.Set<WhatsAppChat>().AsNoTracking().SingleAsync(row => row.WaId == phone, Ct)).AssistantBurstMessageId);
            Assert.Null((await decisions.SingleAsync(row => row.Id == menuAction.Id, Ct)).SelectedButtonPosition);
        }

        await ClickAsync(choice, true);
        await ClickAsync(choice, true);
        var final = await chats.SingleAsync(Ct);
        Assert.Null(final.AssistantBurstMessageId);
        Assert.Equal(expectedCalls, model.Calls);
        if (example == Example.MenuPerson)
        {
            Assert.Equal(WhatsAppAttentionMode.Person, final.AttentionMode);
            Assert.Equal(WhatsAppNeedsPersonReason.RequestedPerson, final.NeedsPersonReason);
            return;
        }
        Assert.Null(final.NeedsPersonAtUtc);
        Assert.Equal(WhatsAppAttentionMode.Assistant, final.AttentionMode);
        var answers = decisions.Where(row => row.Id != first.Id && row.Id != menuAction.Id);
        if (example is Example.Revoked or Example.RevokedRollback)
        {
            var notice = await answers.SingleAsync(Ct);
            var noticeId = Assert.IsType<Guid>(notice.OutboxMessageId);
            var safe = await ReadAsync(services, db, noticeId);
            Assert.Contains("ya no está disponible", safe.Body);
            Assert.Null(safe.ListRows);
            if (example == Example.RevokedRollback) Assert.Null(safe.ReplyButtons);
            else Assert.NotNull(safe.ReplyButtons);
            Assert.True(await BeginAsync(receiver, tenantId, channelId, noticeId, safe));
            Assert.Null(notice.DefinitionId);
            Assert.False(await db.Set<WhatsAppChatMessage>().AnyAsync(row => row.ChatId == chat.Id &&
                row.Direction == WhatsAppMessageDirection.Outbound && row.Id != menuAction.MessageId && row.Id != first.MessageId &&
                row.Text != null && row.Text.Contains("Gastos"), Ct));
            return;
        }
        var answer = await answers.SingleAsync(Ct);
        Assert.Equal(answer.MessageId, (await outbound.SingleAsync(row => row.Id != first.MessageId && row.Id != menuAction.MessageId, Ct)).Id);
        var answerId = Assert.IsType<Guid>(answer.OutboxMessageId);
        var result = await ReadAsync(services, db, answerId);
        if (example is Example.Hours or Example.Rollback)
        {
            Assert.Equal("De 9 a 18", result.Body);
            if (example == Example.Rollback) Assert.Null(result.ReplyButtons);
        }
        else
        {
            Assert.Equal(nameof(ConversationActionKind.OfferForm), answer.Kind);
            Assert.Equal(formId, answer.DefinitionId);
            Assert.NotNull(result.Flow);
        }
        Assert.True(await BeginAsync(receiver, tenantId, channelId, answerId, result));

        async Task DeliverAsync(Guid outboxId)
        {
            await WhatsAppFormSendTests.DrainOutboxAsync(host.Services);
            Assert.NotNull((await decisions.SingleAsync(row => row.OutboxMessageId == outboxId, Ct)).ProviderAttemptAtUtc);
            Assert.Equal(OutboxStatus.Sent, await db.Set<OutboxMessage>().Where(row => row.Id == outboxId).Select(row => row.Status).SingleAsync(Ct));
        }

        async Task ClickAsync(WhatsAppReplyButton option, bool row = false, string? target = null)
        {
            var to = target ?? number;
            var kind = row ? "list_reply" : "button_reply";
            var item = new
            {
                from = phone.TrimStart('+'),
                id = "wamid.menu." + Guid.NewGuid().ToString("N"),
                type = "interactive",
                interactive = new Dictionary<string, object> { ["type"] = kind, [kind] = new { id = option.Id, title = option.Title } },
                timestamp = receiver.GetRequiredService<TimeProvider>().GetUtcNow().ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture),
            };
            var value = new { messaging_product = "whatsapp", metadata = new { phone_number_id = to }, messages = new[] { item } };
            var entry = new { id = "waba-" + to, changes = new[] { new { field = "messages", value } } };
            using var response = await WhatsAppAttentionJourney.WebhookAsync(client,
                JsonSerializer.Serialize(new { @object = "whatsapp_business_account", entry = new[] { entry } }), Ct);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            await receiver.GetRequiredService<IWhatsAppInboundDrain>().ProcessPendingAsync(Ct);
        }
    }

    private static async Task ConfigureAsync(IServiceProvider services, ApplicationDbContext db, Guid channelId)
    {
        var attention = services.GetRequiredService<IWhatsAppAttentionService>();
        var settings = (await attention.GetAsync(Ct)).Value;
        var saved = await attention.SaveAsync(settings with
        {
            Customers = new(WhatsAppAttentionMode.Assistant, WhatsAppAttentionReturnRule.Never, null, settings.Customers.Version),
        }, Ct);
        Assert.True(saved.IsSuccess, saved.Error.Code);
        var bot = WhatsAppBot.Create(channelId);
        WhatsAppBotOption option = new(Guid.NewGuid(), "Horarios", WhatsAppBotAction.Reply, null, "De 9 a 18");
        Assert.True(bot.Update("Hola", "Cerrado", WhatsAppChannel.PlatformUsageTimeZoneId, [], [option], false, false, null).IsSuccess);
        Assert.True((await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            db.Add(bot);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct)).IsSuccess);
    }

    private static async Task<Guid> PublishAsync(HttpClient owner, IServiceProvider root, IServiceProvider services,
        ApplicationDbContext db, string name, string prefix, string audience)
    {
        var form = await WhatsAppFormSendTests.CreateAndPublishFormAsync(owner, root, name, prefix, audience, null);
        var changed = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            var definition = await db.Set<FormDefinition>().SingleAsync(row => row.Id == form.FormId, ct);
            return definition.SetOfferWhen("Cuando pida cargar " + name);
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(changed.IsSuccess);
        return form.FormId;
    }

    private static async Task ConsumeAsync(IServiceProvider root, RunWhatsAppAssistantTurn job, Example example)
    {
        await using var scope = root.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(job.TenantId!.Value);
        var worker = services.GetRequiredService<IQueuedMessageConsumer<RunWhatsAppAssistantTurn>>();
        if (example == Example.Abandoned) await worker.GiveUpAsync(job, Ct);
        else if (example == Example.Exhausted)
        {
            var work = services.GetRequiredService<IOrganizationTurnWork<RunWhatsAppAssistantTurns>>();
            var turn = new RunWhatsAppAssistantTurns(job.TenantId, Guid.NewGuid());
            var item = new OrganizationTurnItem(job.ChatId, 1) { Version = job.MessageId, VersionAtUtc = job.DueAtUtc };
            await work.RecordRetryAsync(turn, item, null, Ct);
        }
        else Assert.True((await worker.ConsumeAsync(job, Ct)).IsSuccess);
    }

    private static async Task TakeAsync(IServiceProvider services, Guid chatId)
    {
        Assert.True((await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            var chat = await services.GetRequiredService<IWhatsAppChatRepository>().GetByIdForUpdateAsync(chatId, ct);
            chat!.ChangeAttention(WhatsAppAttentionMode.Person, false, null, services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct)).IsSuccess);
    }

    private static async Task<WhatsAppOutboundMessage> ReadAsync(IServiceProvider services, ApplicationDbContext db, Guid id)
    {
        var payload = await db.Set<OutboxMessage>().AsNoTracking().Where(row => row.Id == id).Select(row => row.EncryptedPayload).SingleAsync(Ct);
        var body = services.GetRequiredService<IPayloadProtector>().Unprotect(payload);
        var result = Assert.IsType<WhatsAppOutboundMessage>(JsonSerializer.Deserialize<WhatsAppOutboundMessage>(body));
        result.Validate();
        return result;
    }

    private static async Task<bool> BeginAsync(IServiceProvider root, Guid tenantId, Guid channelId, Guid id, WhatsAppOutboundMessage reply)
    {
        await using var scope = root.CreateAsyncScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        var service = scope.ServiceProvider.GetRequiredService<IWhatsAppAssistantDeliveryService>();
        var outcome = await service.BeginAsync(id, reply, channelId, Ct);
        Assert.True(outcome.IsSuccess);
        return outcome.Value;
    }

    private sealed class MenuAgent(Example example) : IConversationAgent, IConversationAgentReader
    {
        private readonly WhatsAppAssistantTurnTests.FakeAgent _reader = new();
        internal bool ChangeKnowledge { get; set; }
        internal bool RevokeAnswers { get; set; }
        internal int Calls { get; private set; }

        public Task<Result<ConversationProposal>> ProposeAsync(ConversationTurn turn, CancellationToken ct)
        {
            Calls++;
            if (example == Example.Exact) return _reader.ProposeAsync(turn, ct);
            if (example == Example.Multiple)
                return Task.FromResult<Result<ConversationProposal>>(new ConversationProposal(
                [
                    new(null, ConversationActionKind.AnswerFromKnowledge, null, "Abrimos los sábados de 9 a 13.", null, [], []),
                    new(null, ConversationActionKind.AnswerFromKnowledge, null, "No tengo el dato de ventas.", null, [], []),
                ]));
            if (example == Example.Retry && Calls == 1) return Task.FromResult<Result<ConversationProposal>>(ConversationAgentErrors.Retryable);
            if (example == Example.Monthly) return Task.FromResult<Result<ConversationProposal>>(ConversationAgentErrors.MonthlyLimitReached);
            if (example == Example.Failure) return Task.FromResult<Result<ConversationProposal>>(ConversationAgentErrors.ProviderFailed);
            var missing = example == Example.Missing;
            return Task.FromResult<Result<ConversationProposal>>(new ConversationProposal(
                [new(null, ConversationActionKind.AnswerFromKnowledge, null, missing ? Unknown : General, null, [], [])])
            {
                UnansweredTopic = missing ? new(turn.TurnId, turn.ChannelConversationId, Topic, "Consultar el precio de la entrega.") : null,
            });
        }

        public async Task<Result<ConversationAgentConfig>> GetAsync(Guid? agentId, CancellationToken ct)
        {
            var config = (await _reader.GetAsync(agentId, ct)).Value;
            return config with
            {
                Cases = example == Example.Exact ? config.Cases : [],
                KnowledgeVersion = ChangeKnowledge ? 2u : 1u,
                Limits = config.Limits with
                {
                    Customers = config.Limits.Customers with
                    {
                        RepliesPerDay = 8,
                        AllowedActions = RevokeAnswers ? [ConversationActionKind.Ignore] : config.Limits.Customers.AllowedActions,
                    },
                },
            };
        }

        public Task<Result<string>> SuggestReplyAsync(ConversationTurn turn, CancellationToken ct) => _reader.SuggestReplyAsync(turn, ct);
        public Task<Result> CheckCanTakeChatAsync(StructuredConversationInbox inbox, CancellationToken ct) => _reader.CheckCanTakeChatAsync(inbox, ct);
        public Task<Result<PagedResult<ConversationAgentIdentity>>> ListAsync(ConversationAgentListRequest request, CancellationToken ct) =>
            _reader.ListAsync(request, ct);
        public Task<Result<ConversationAgentFilterCounts>> CountAsync(string? search, CancellationToken ct) => _reader.CountAsync(search, ct);
        public Task<bool> HasMultipleActiveAsync(CancellationToken ct) => _reader.HasMultipleActiveAsync(ct);
        public Task<bool> LockActiveAsync(Guid agentId, CancellationToken ct) => _reader.LockActiveAsync(agentId, ct);
        public Task<IReadOnlyList<ConversationAgentIdentity>> ReadIdentitiesAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct) =>
            _reader.ReadIdentitiesAsync(ids, ct);
    }
}

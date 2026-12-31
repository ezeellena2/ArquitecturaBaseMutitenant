using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>
/// B3 de la E11, bot de Plataforma: «Entrar a mi cuenta» va primero, ocupa un lugar de los 10 y se conserva aunque el
/// pedido no la mande. Con las consultas prendidas la entrada queda en su conversación, el bot manda el menú y esa opción
/// responde con el ingreso de la Etapa 8, sin el pie de «solo sirve para entrar» y sin quedar en la conversación: a una
/// cuenta vinculada, el botón «Entrar a mi cuenta», que abre el ingreso, sin enlace secreto (base de la 12, 179).
/// Base propia: el número de Plataforma es global.
/// </summary>
public sealed class PlatformWhatsAppBotTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_system_option_goes_first_and_with_consultations_on_it_answers_with_the_sign_in_reply()
    {
        var phoneNumberId = WhatsAppAttentionJourney.NewNumberId();
        await using var host = WhatsAppAttentionJourney.Host(factory, new FakeGraph(), settings: new Dictionary<string, string>
        {
            ["WhatsApp:PhoneNumberId"] = phoneNumberId,
            ["WhatsApp:AccessToken"] = "configured-token",
        });
        using var client = await OperatorAsync(host);

        var initial = await WhatsAppAttentionJourney.JsonAsync(await client.GetAsync("/api/platform/whatsapp/bot", Ct), Ct);
        var system = Assert.Single(initial.GetProperty("menu").EnumerateArray());
        Assert.True(system.GetProperty("isSystem").GetBoolean());
        Assert.Equal(PlatformWhatsAppBot.SignInOptionId, system.GetProperty("id").GetGuid());
        Assert.Equal(0u, initial.GetProperty("version").GetUInt32());

        using var tooMany = await client.PutAsJsonAsync("/api/platform/whatsapp/bot",
            Bot([.. Enumerable.Range(1, 10).Select(index => (object)new { label = "Opción " + index, action = "Reply", reply = "Respuesta" })], 0), Ct);
        Assert.Equal(HttpStatusCode.BadRequest, tooMany.StatusCode);
        Assert.Equal(WhatsAppErrors.BotTooManyOptionsCode, (await WhatsAppAttentionJourney.JsonAsync(tooMany, Ct)).GetProperty("code").GetString());
        using var saved = await client.PutAsJsonAsync("/api/platform/whatsapp/bot",
            Bot([new { id = PlatformWhatsAppBot.SignInOptionId, label = "Otra", action = "Reply", reply = "No se guarda" },
                new { label = "Horarios", action = "Reply", reply = "Abrimos de 9 a 18" }], 0), Ct);
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        var menu = (await WhatsAppAttentionJourney.JsonAsync(saved, Ct)).GetProperty("menu").EnumerateArray().ToArray();
        Assert.Equal([(PlatformWhatsAppBot.SignInOptionId, true), (menu[1].GetProperty("id").GetGuid(), false)],
            menu.Select(option => (option.GetProperty("id").GetGuid(), option.GetProperty("isSystem").GetBoolean())));
        Assert.Equal("Horarios", menu[1].GetProperty("label").GetString());

        var number = (await WhatsAppAttentionJourney.JsonAsync(await client.GetAsync("/api/platform/whatsapp/number", Ct), Ct)).GetProperty("number");
        using var consultations = await client.PutAsJsonAsync("/api/platform/whatsapp/number",
            new { consultationsEnabled = true, version = number.GetProperty("version").GetUInt32() }, Ct);
        Assert.Equal(HttpStatusCode.OK, consultations.StatusCode);

        using var anonymous = WhatsAppAttentionJourney.Client(host);
        var person = "+54911" + System.Security.Cryptography.RandomNumberGenerator.GetInt32(30_000_000, 59_999_999)
            .ToString(System.Globalization.CultureInfo.InvariantCulture);
        await InboundAsync(host, anonymous, phoneNumberId, person, new { type = "text", text = new { body = "Hola" } });
        var welcome = Assert.Single(await OutboxAsync(host, person));
        Assert.Equal("Bienvenidos", welcome.Body);
        Assert.Equal([BotButtons.Option(PlatformWhatsAppBot.SignInOptionId), BotButtons.Option(menu[1].GetProperty("id").GetGuid())],
            welcome.ListRows!.Select(row => row.Id));
        Assert.Equal("Entrar a mi cuenta", welcome.ListRows![0].Title);

        await InboundAsync(host, anonymous, phoneNumberId, person, new
        {
            type = "interactive",
            interactive = new
            {
                type = "list_reply",
                list_reply = new { id = BotButtons.Option(PlatformWhatsAppBot.SignInOptionId), title = "Entrar a mi cuenta" }
            }
        });
        var replies = await OutboxAsync(host, person);
        Assert.Equal(2, replies.Count);
        Assert.NotEqual("Bienvenidos", replies[1].Body);
        Assert.Null(replies[1].Footer);

        await using var scope = host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var chat = await db.Set<PlatformWhatsAppChat>().AsNoTracking().SingleAsync(value => value.WaId == person, Ct);
        var messages = await db.Set<PlatformWhatsAppChatMessage>().AsNoTracking().Where(value => value.ChatId == chat.Id)
            .OrderBy(value => value.CreatedAtUtc).ThenBy(value => value.Id).Select(value => new { value.Direction, value.Text }).ToArrayAsync(Ct);
        var inbound = db.Set<PlatformWhatsAppChatMessage>().Where(message => message.ChatId == chat.Id
            && message.Direction == WhatsAppMessageDirection.Inbound).Select(message => message.Wamid);
        var originals = await db.Set<WhatsAppMessage>().AsNoTracking().Where(row => inbound.Contains(row.Wamid)).ToArrayAsync(Ct);
        Assert.Equal(2, originals.Length);
        Assert.All(originals, row =>
        {
            Assert.Null(row.EncryptedText);
            Assert.Null(row.EncryptedProfileName);
            Assert.Null(row.ContactId);
        });
        Assert.Equal(["Hola", "Entrar a mi cuenta"], messages.Where(message => message.Direction == WhatsAppMessageDirection.Inbound).Select(message => message.Text));
        Assert.Equal(["Bienvenidos"], messages.Where(message => message.Direction == WhatsAppMessageDirection.Outbound).Select(message => message.Text));

        // Una cuenta vinculada recibe el botón «Entrar a mi cuenta», que abre el ingreso: ningún token ni enlace secreto.
        var linked = "+54911" + System.Security.Cryptography.RandomNumberGenerator.GetInt32(60_000_000, 89_999_999)
            .ToString(System.Globalization.CultureInfo.InvariantCulture);
        await VerifiedPhoneAccountAsync(host, linked);
        await InboundAsync(host, anonymous, phoneNumberId, linked, new { type = "text", text = new { body = "Hola" } });
        await InboundAsync(host, anonymous, phoneNumberId, linked, new
        {
            type = "interactive",
            interactive = new
            {
                type = "list_reply",
                list_reply = new { id = BotButtons.Option(PlatformWhatsAppBot.SignInOptionId), title = "Entrar a mi cuenta" }
            }
        });
        var signIn = (await OutboxAsync(host, linked))[^1];
        Assert.Equal("/login", new Uri(signIn.LinkUrl!).AbsolutePath);
        Assert.Empty(new Uri(signIn.LinkUrl!).Query);
        Assert.Empty(new Uri(signIn.LinkUrl!).Fragment);
        Assert.Equal("Entrar a mi cuenta", signIn.LinkLabel);
        Assert.StartsWith("Hola, Persona. Para entrar a ", signIn.Body, StringComparison.Ordinal);
        Assert.Null(signIn.Footer);
    }

    [Fact]
    public async Task Operators_answer_consultations_and_only_those_who_read_accounts_see_the_account()
    {
        var phoneNumberId = WhatsAppAttentionJourney.NewNumberId();
        await using var host = WhatsAppAttentionJourney.Host(factory, new FakeGraph(), settings: new Dictionary<string, string>
        {
            ["WhatsApp:PhoneNumberId"] = phoneNumberId,
            ["WhatsApp:AccessToken"] = "configured-token",
        });
        using var manager = await OperatorAsync(host, PlatformPermissions.WhatsApp.Manage, PlatformPermissions.WhatsApp.Attend, PlatformPermissions.Accounts.Read);
        using var attendant = await OperatorAsync(host, PlatformPermissions.WhatsApp.Attend);
        var number = (await WhatsAppAttentionJourney.JsonAsync(await manager.GetAsync("/api/platform/whatsapp/number", Ct), Ct)).GetProperty("number");
        Assert.False((await WhatsAppAttentionJourney.JsonAsync(await manager.GetAsync("/api/platform/whatsapp/number", Ct), Ct))
            .GetProperty("consultationsEnabled").GetBoolean());
        using (var on = await manager.PutAsJsonAsync("/api/platform/whatsapp/number",
            new { consultationsEnabled = true, version = number.GetProperty("version").GetUInt32() }, Ct))
            Assert.Equal(HttpStatusCode.OK, on.StatusCode);

        var person = WhatsAppAttentionJourney.NewPhone();
        var account = await VerifiedPhoneAccountAsync(host, person);
        using var anonymous = WhatsAppAttentionJourney.Client(host);
        await WhatsAppAttentionJourney.ReceiveAsync(host, anonymous, phoneNumberId, person, "Necesito ayuda", Ct);

        var seen = Consultation(await WhatsAppAttentionJourney.JsonAsync(await manager.GetAsync("/api/platform/whatsapp/conversations", Ct), Ct), person);
        Assert.Equal(account, seen.GetProperty("accountId").GetGuid());
        var list = await WhatsAppAttentionJourney.JsonAsync(await attendant.GetAsync("/api/platform/whatsapp/conversations", Ct), Ct);
        var row = Consultation(list, person);
        Assert.Equal(JsonValueKind.Null, row.GetProperty("accountId").ValueKind);
        Assert.Equal(0, list.GetProperty("counts").GetProperty("internal").GetInt32());
        var id = row.GetProperty("id").GetGuid();

        using (var taken = await attendant.PostAsync($"/api/platform/whatsapp/conversations/{id}/take", null, Ct))
            Assert.Equal(HttpStatusCode.OK, taken.StatusCode);
        using (var blocked = await WhatsAppAttentionJourney.PostAsync(manager, $"/api/platform/whatsapp/conversations/{id}/messages", new { text = "Hola" }, Ct))
            Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);
        using (var sent = await WhatsAppAttentionJourney.PostAsync(attendant, $"/api/platform/whatsapp/conversations/{id}/messages", new { text = "Te ayudo" }, Ct))
            Assert.Equal(HttpStatusCode.Created, sent.StatusCode);
        Assert.Contains(await OutboxAsync(host, person), message => message.Body == "Te ayudo");
    }

    [Fact]
    public async Task The_platform_inbox_finds_the_account_of_every_row_in_a_single_query()
    {
        var phoneNumberId = WhatsAppAttentionJourney.NewNumberId();
        await using var host = WhatsAppAttentionJourney.Host(factory, new FakeGraph(), settings: new Dictionary<string, string>
        {
            ["WhatsApp:PhoneNumberId"] = phoneNumberId,
            ["WhatsApp:AccessToken"] = "configured-token",
        });
        var (manager, managerId) = await OperatorAccountAsync(host,
            PlatformPermissions.WhatsApp.Manage, PlatformPermissions.WhatsApp.Attend, PlatformPermissions.Accounts.Read);
        using (manager)
        {
            var number = (await WhatsAppAttentionJourney.JsonAsync(await manager.GetAsync("/api/platform/whatsapp/number", Ct), Ct)).GetProperty("number");
            using var on = await manager.PutAsJsonAsync("/api/platform/whatsapp/number",
                new { consultationsEnabled = true, version = number.GetProperty("version").GetUInt32() }, Ct);
            Assert.Equal(HttpStatusCode.OK, on.StatusCode);
        }
        using var anonymous = WhatsAppAttentionJourney.Client(host);
        var first = WhatsAppAttentionJourney.NewPhone();
        var firstAccount = await VerifiedPhoneAccountAsync(host, first);
        await WhatsAppAttentionJourney.ReceiveAsync(host, anonymous, phoneNumberId, first, "Necesito ayuda", Ct);

        var sql = new QueryCounter();
        await using var measured = host.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.AddDbContext<ApplicationDbContext>(options => options.AddInterceptors(sql));
            services.Replace(ServiceDescriptor.Scoped<ICurrentUser>(_ => new PlatformOperator(managerId)));
        }));
        var (_, oneRowQueries) = await ListAsync();

        // Dos filas más, una sin cuenta: la lectura hace las mismas consultas y cada fila conserva su cuenta.
        var second = WhatsAppAttentionJourney.NewPhone();
        var third = WhatsAppAttentionJourney.NewPhone();
        var thirdAccount = await VerifiedPhoneAccountAsync(host, third);
        await WhatsAppAttentionJourney.ReceiveAsync(host, anonymous, phoneNumberId, second, "Hola", Ct);
        await WhatsAppAttentionJourney.ReceiveAsync(host, anonymous, phoneNumberId, third, "Buenas", Ct);
        var (rows, threeRowQueries) = await ListAsync();

        Assert.Equal(oneRowQueries, threeRowQueries);
        Assert.Equal(firstAccount, Assert.Single(rows, row => row.DisplayNumber == first).AccountId);
        Assert.Null(Assert.Single(rows, row => row.DisplayNumber == second).AccountId);
        Assert.Equal(thirdAccount, Assert.Single(rows, row => row.DisplayNumber == third).AccountId);

        async Task<(IReadOnlyList<WhatsAppConversationRowResponse> Rows, int Queries)> ListAsync()
        {
            await using var scope = measured.Services.CreateAsyncScope();
            var service = scope.ServiceProvider.GetRequiredService<IPlatformWhatsAppConversationService>();
            sql.Target = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            // Calienta los permisos en caché: el recorrido medido es el mismo con una fila y con tres.
            Assert.True((await service.ListAsync(null, new WhatsAppConversationListRequest(), Ct)).IsSuccess);
            sql.Reset();
            var list = await service.ListAsync(null, new WhatsAppConversationListRequest(), Ct);
            Assert.True(list.IsSuccess);
            return (list.Value.Conversations.Items, sql.Count);
        }
    }

    [Fact]
    public async Task A_reply_to_an_operator_template_stays_with_the_operator_while_an_old_template_restarts_with_the_bot()
    {
        var phoneNumberId = WhatsAppAttentionJourney.NewNumberId();
        var wabaId = "waba-platform-" + phoneNumberId;
        var templates = new FakeTemplates();
        await using var host = WhatsAppAttentionJourney.Host(factory, new FakeGraph(), settings: new Dictionary<string, string>
        {
            ["WhatsApp:PhoneNumberId"] = phoneNumberId,
            ["WhatsApp:AccessToken"] = "configured-token",
            ["WhatsApp:BusinessAccountId"] = wabaId,
        }, templates: templates);
        var (operatorClient, operatorId) = await OperatorAccountAsync(host,
            PlatformPermissions.WhatsApp.Manage, PlatformPermissions.WhatsApp.Attend);
        using var _ = operatorClient;

        var number = (await WhatsAppAttentionJourney.JsonAsync(await operatorClient.GetAsync("/api/platform/whatsapp/number", Ct), Ct)).GetProperty("number");
        using (var on = await operatorClient.PutAsJsonAsync("/api/platform/whatsapp/number",
            new { consultationsEnabled = true, version = number.GetProperty("version").GetUInt32() }, Ct))
            Assert.Equal(HttpStatusCode.OK, on.StatusCode);

        using var teamResponse = await WhatsAppAttentionJourney.PostAsync(operatorClient, "/api/platform/whatsapp/teams",
            new { name = "Soporte", memberIds = new[] { operatorId } }, Ct);
        Assert.Equal(HttpStatusCode.Created, teamResponse.StatusCode);
        var teamId = (await WhatsAppAttentionJourney.JsonAsync(teamResponse, Ct)).GetProperty("id").GetGuid();

        using var createdTemplate = await WhatsAppAttentionJourney.PostAsync(operatorClient, "/api/platform/whatsapp/templates", new
        {
            name = "Seguimiento",
            category = "Utility",
            language = "es-AR",
            body = "Hola {{1}}, seguimos tu consulta.",
            variables = new[] { new { label = "nombre", example = "Ana" } },
        }, Ct);
        Assert.Equal(HttpStatusCode.Created, createdTemplate.StatusCode);
        var templateId = (await WhatsAppAttentionJourney.JsonAsync(createdTemplate, Ct)).GetProperty("id").GetGuid();
        templates.Accounts[wabaId] = [new("1", "seguimiento", "es_AR", WhatsAppTemplateStatus.Approved, WhatsAppTemplateCategory.Utility, null)];
        await host.Services.GetRequiredService<WhatsAppTemplateSyncJob>().RunOnceAsync(Ct);

        using var anonymous = WhatsAppAttentionJourney.Client(host);
        var recent = WhatsAppAttentionJourney.NewPhone();
        var oldTemplate = WhatsAppAttentionJourney.NewPhone();
        await WhatsAppAttentionJourney.ReceiveAsync(host, anonymous, phoneNumberId, recent, "Necesito ayuda", Ct, TimeProvider.System.GetUtcNow().AddHours(-25));
        await WhatsAppAttentionJourney.ReceiveAsync(host, anonymous, phoneNumberId, oldTemplate, "Consulta vieja", Ct, TimeProvider.System.GetUtcNow().AddHours(-31));

        var list = await WhatsAppAttentionJourney.JsonAsync(await operatorClient.GetAsync("/api/platform/whatsapp/conversations?pageSize=50", Ct), Ct);
        var recentRow = Consultation(list, recent);
        var oldRow = Consultation(list, oldTemplate);
        var recentId = recentRow.GetProperty("id").GetGuid();
        var oldId = oldRow.GetProperty("id").GetGuid();

        // Caso 1: plantilla reciente del operador con ventana cerrada → la respuesta sigue con él, en su equipo, sin bienvenida.
        using (var transfer = await WhatsAppAttentionJourney.PostAsync(operatorClient, $"/api/platform/whatsapp/conversations/{recentId}/transfer",
            new { teamId, version = recentRow.GetProperty("version").GetUInt32() }, Ct))
            Assert.Equal(HttpStatusCode.OK, transfer.StatusCode);
        using (var sentTemplate = await WhatsAppAttentionJourney.PostAsync(operatorClient, $"/api/platform/whatsapp/conversations/{recentId}/templates",
            new { templateId, variables = new[] { "Ana" } }, Ct))
            Assert.Equal(HttpStatusCode.Created, sentTemplate.StatusCode);
        var outboxBeforeRecent = (await OutboxAsync(host, recent)).Count;
        await WhatsAppAttentionJourney.ReceiveAsync(host, anonymous, phoneNumberId, recent, "Gracias, sigo acá", Ct);

        var recentAfter = (await WhatsAppAttentionJourney.JsonAsync(
            await operatorClient.GetAsync($"/api/platform/whatsapp/conversations/{recentId}", Ct), Ct)).GetProperty("conversation");
        Assert.True(recentAfter.GetProperty("assignedToMe").GetBoolean());
        Assert.Equal(teamId, recentAfter.GetProperty("team").GetProperty("id").GetGuid());
        Assert.Equal(outboxBeforeRecent, (await OutboxAsync(host, recent)).Count);

        // Caso 2: plantilla de hace 30 h → reinicia con el bot.
        using (var transferOld = await WhatsAppAttentionJourney.PostAsync(operatorClient, $"/api/platform/whatsapp/conversations/{oldId}/transfer",
            new { teamId, version = oldRow.GetProperty("version").GetUInt32() }, Ct))
            Assert.Equal(HttpStatusCode.OK, transferOld.StatusCode);
        using (var takenOld = await operatorClient.PostAsync($"/api/platform/whatsapp/conversations/{oldId}/take", null, Ct))
            Assert.Equal(HttpStatusCode.OK, takenOld.StatusCode);
        await using (var scope = host.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<Application.Interfaces.Persistence.IUnitOfWork>().ExecuteInTransactionAsync(_ =>
            {
                scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<PlatformWhatsAppChatMessage>().Add(
                    PlatformWhatsAppChatMessage.Outbound(oldId, WhatsAppChatMessageKind.Template, operatorId, "Operador", "Hola viejo",
                        Guid.CreateVersion7(), templateId, TimeProvider.System.GetUtcNow().UtcDateTime.AddHours(-30)));
                return Task.FromResult(Result.Success());
            }, Application.Interfaces.Persistence.CommitPolicy.OnSuccess, Ct);
        }
        var outboxBeforeOld = (await OutboxAsync(host, oldTemplate)).Count;
        await WhatsAppAttentionJourney.ReceiveAsync(host, anonymous, phoneNumberId, oldTemplate, "Hola de nuevo", Ct);

        var oldAfter = (await WhatsAppAttentionJourney.JsonAsync(
            await operatorClient.GetAsync($"/api/platform/whatsapp/conversations/{oldId}", Ct), Ct)).GetProperty("conversation");
        Assert.Equal(JsonValueKind.Null, oldAfter.GetProperty("assignee").ValueKind);
        Assert.Equal(JsonValueKind.Null, oldAfter.GetProperty("team").ValueKind);
        Assert.True((await OutboxAsync(host, oldTemplate)).Count > outboxBeforeOld);

        // Caso 3 (KAN-38): plantilla reciente en una consulta sin equipo que después quedó sin tomar (la baja de la cuenta de
        // quien la tenía la libera) → no hay con quién seguir: reinicia con el bot.
        var released = WhatsAppAttentionJourney.NewPhone();
        await WhatsAppAttentionJourney.ReceiveAsync(host, anonymous, phoneNumberId, released, "Consulta sin equipo", Ct, TimeProvider.System.GetUtcNow().AddHours(-25));
        var releasedId = Consultation(await WhatsAppAttentionJourney.JsonAsync(
            await operatorClient.GetAsync("/api/platform/whatsapp/conversations?pageSize=50", Ct), Ct), released).GetProperty("id").GetGuid();
        using (var sentToReleased = await WhatsAppAttentionJourney.PostAsync(operatorClient, $"/api/platform/whatsapp/conversations/{releasedId}/templates",
            new { templateId, variables = new[] { "Ana" } }, Ct))
            Assert.Equal(HttpStatusCode.Created, sentToReleased.StatusCode);
        await using (var scope = host.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<Application.Interfaces.Persistence.IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            {
                var chat = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<PlatformWhatsAppChat>()
                    .SingleAsync(value => value.Id == releasedId, ct);
                Assert.True(chat.IsTaken);
                chat.Transfer(null, null, TimeProvider.System.GetUtcNow().UtcDateTime);
                return Result.Success();
            }, Application.Interfaces.Persistence.CommitPolicy.OnSuccess, Ct);
        }
        var outboxBeforeReleased = (await OutboxAsync(host, released)).Count;
        await WhatsAppAttentionJourney.ReceiveAsync(host, anonymous, phoneNumberId, released, "Sigo esperando", Ct);

        var releasedAfter = (await WhatsAppAttentionJourney.JsonAsync(
            await operatorClient.GetAsync($"/api/platform/whatsapp/conversations/{releasedId}", Ct), Ct)).GetProperty("conversation");
        Assert.Equal(JsonValueKind.Null, releasedAfter.GetProperty("assignee").ValueKind);
        Assert.Equal(JsonValueKind.Null, releasedAfter.GetProperty("team").ValueKind);
        Assert.True((await OutboxAsync(host, released)).Count > outboxBeforeReleased);
    }

    private static JsonElement Consultation(JsonElement list, string waId) =>
        list.GetProperty("conversations").GetProperty("items").EnumerateArray().Single(row => row.GetProperty("displayNumber").GetString() == waId);

    internal static async Task<Guid> VerifiedPhoneAccountAsync(WebApplicationFactory<Program> host, string phone, DateTime? verifiedAtUtc = null)
    {
        await using var scope = host.Services.CreateAsyncScope();
        var user = Guid.Empty;
        await scope.ServiceProvider.GetRequiredService<Application.Interfaces.Persistence.IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            user = (await scope.ServiceProvider.GetRequiredService<Application.Interfaces.Persistence.IUserRepository>()
                .CreateAsync("Persona", "es-AR", "America/Argentina/Buenos_Aires", ct)).Id;
            var method = Domain.Authentication.LoginMethod.CreatePhone(user, Domain.ValueObjects.PhoneNumber.Create(phone).Value);
            method.Verify(verifiedAtUtc ?? scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime);
            scope.ServiceProvider.GetRequiredService<Application.Interfaces.Persistence.ILoginMethodRepository>().Add(method);
            return Domain.Results.Result.Success();
        }, Application.Interfaces.Persistence.CommitPolicy.OnSuccess, Ct);
        return user;
    }

    internal static object Bot(object[] menu, uint version) => new
    {
        welcome = "Bienvenidos",
        outOfHours = "Estamos cerrados",
        schedule = new
        {
            timeZoneId = "America/Argentina/Buenos_Aires",
            days = Enum.GetValues<DayOfWeek>().Select(day => new { day = day.ToString(), from = "00:00:00", to = "23:59:59" }).ToArray(),
        },
        menu,
        version,
    };

    internal static async Task InboundAsync(WebApplicationFactory<Program> host, HttpClient client, string phoneNumberId, string from, object content)
    {
        var message = new Dictionary<string, object>
        {
            ["from"] = from.TrimStart('+'),
            ["id"] = "wamid.platform." + Guid.NewGuid().ToString("N"),
            ["timestamp"] = TimeProvider.System.GetUtcNow().ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture),
        };
        foreach (var property in JsonSerializer.SerializeToElement(content).EnumerateObject()) message[property.Name] = property.Value;
        var body = JsonSerializer.Serialize(new
        {
            @object = "whatsapp_business_account",
            entry = new[] { new { id = "waba-platform", changes = new[] { new { field = "messages", value = new
            {
                messaging_product = "whatsapp",
                metadata = new { display_phone_number = "5491100000000", phone_number_id = phoneNumberId },
                messages = new[] { message },
            } } } } },
        });
        using var received = await WhatsAppAttentionJourney.WebhookAsync(client, body, Ct);
        Assert.Equal(HttpStatusCode.OK, received.StatusCode);
        await host.Services.GetRequiredService<IWhatsAppInboundDrain>().ProcessPendingAsync(Ct);
    }

    internal static async Task<IReadOnlyList<WhatsAppOutboundMessage>> OutboxAsync(WebApplicationFactory<Program> host, string to)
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

    internal static async Task<HttpClient> OperatorAsync(WebApplicationFactory<Program> host, params string[] permissions) =>
        (await OperatorAccountAsync(host, permissions)).Client;

    private static async Task<(HttpClient Client, Guid UserId)> OperatorAccountAsync(WebApplicationFactory<Program> host, params string[] permissions)
    {
        var client = WhatsAppAttentionJourney.Client(host);
        var account = await AccountJourney.RegisterAsync(host, client, Ct);
        await PlatformOperators.GrantAsync(host.Services, account.UserId, permissions.Length == 0 ? [PlatformPermissions.WhatsApp.Manage] : permissions, Ct);
        await AccountJourney.AuthorizeAsync(client, "platform", Ct);
        return (client, account.UserId);
    }

    private sealed class PlatformOperator(Guid userId) : ICurrentUser
    {
        public Guid? UserId => userId;
        public Access? Access => Domain.Users.Access.Platform;
    }
}

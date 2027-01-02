using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Tenancy;

/// <summary>
/// La parte de WhatsApp en la matriz (E9): el número, la plantilla, el contacto, la difusión, el equipo y los chats de
/// otra organización responden 404, también desde las rutas de Plataforma; el chat vinculado de otra persona, también.
/// </summary>
public sealed partial class RouteIsolationMatrixTests
{
    static partial void AddWhatsAppCases(Dictionary<string, RouteCase> cases)
    {
        const string root = "/api/organization/whatsapp";
        cases[$"GET {root}/numbers/{{id:guid}}"] = Foreign(w => Business($"{root}/numbers/{w.B("whatsapp.number")}"));
        cases[$"PUT {root}/numbers/{{id:guid}}"] = Foreign(w => Business($"{root}/numbers/{w.B("whatsapp.number")}",
            new { companyId = (Guid?)null, version = 1 }));
        cases[$"DELETE {root}/numbers/{{id:guid}}"] = Foreign(w => Business($"{root}/numbers/{w.B("whatsapp.number")}?version=1"));
        cases[$"POST {root}/numbers/{{id:guid}}/check"] = Foreign(w => Business($"{root}/numbers/{w.B("whatsapp.number")}/check", new { version = 1 }));
        cases[$"GET {root}/numbers/{{id:guid}}/bot"] = Foreign(w => Business($"{root}/numbers/{w.B("whatsapp.number")}/bot"));
        cases[$"PUT {root}/numbers/{{id:guid}}/bot"] = Foreign(w => Business($"{root}/numbers/{w.B("whatsapp.number")}/bot", new
        {
            welcome = "Bienvenidos",
            outOfHours = "Estamos cerrados",
            schedule = new
            {
                timeZoneId = "America/Argentina/Buenos_Aires",
                days = Enum.GetValues<DayOfWeek>().Select(day => new { day = day.ToString(), from = "00:00:00", to = "23:59:59" }).ToArray(),
            },
            menu = Array.Empty<object>(),
            askPromotions = false,
            offerAccountLink = false,
            employeesTeamId = (Guid?)null,
            version = 1,
        }));
        cases[$"GET {root}/contacts/{{id:guid}}"] = Foreign(w => Business($"{root}/contacts/{w.B("whatsapp.contact")}"));
        cases[$"PUT {root}/contacts/{{id:guid}}"] = Foreign(w => Business($"{root}/contacts/{w.B("whatsapp.contact")}",
            new { name = "Matriz", tags = Array.Empty<string>(), consent = nameof(WhatsAppConsent.NoAnswer), version = 1 }));
        cases[$"GET {root}/contacts/{{id:guid}}/conversations"] = Foreign(w => Business($"{root}/contacts/{w.B("whatsapp.contact")}/conversations"));
        cases[$"GET {root}/contacts/{{id:guid}}/broadcasts"] = Foreign(w => Business($"{root}/contacts/{w.B("whatsapp.contact")}/broadcasts"));
        cases[$"GET {root}/templates/{{id:guid}}"] = Foreign(w => Business($"{root}/templates/{w.B("whatsapp.template")}"));
        cases[$"DELETE {root}/templates/{{id:guid}}"] = Foreign(w => Business($"{root}/templates/{w.B("whatsapp.template")}?version=1"));
        cases[$"GET {root}/broadcasts/{{id:guid}}"] = Foreign(w => Business($"{root}/broadcasts/{w.B("whatsapp.broadcast")}"));
        cases[$"POST {root}/broadcasts/{{id:guid}}/cancel"] = Foreign(w => Business($"{root}/broadcasts/{w.B("whatsapp.broadcast")}/cancel", new { version = 1 }));
        cases[$"POST {root}/broadcasts/{{id:guid}}/resume"] = Foreign(w => Business($"{root}/broadcasts/{w.B("whatsapp.broadcast")}/resume", new { version = 1 }));
        cases[$"POST {root}/broadcasts/{{id:guid}}/reschedule"] = Foreign(w => Business($"{root}/broadcasts/{w.B("whatsapp.broadcast")}/reschedule",
            new { version = 1, scheduledAtUtc = TimeProvider.System.GetUtcNow().UtcDateTime.AddDays(1) }));
        AddTeamCases(cases, root, Caller.Business);
        AddAssistantDirectoryCases(cases, root);
        AddTeamCases(cases, "/api/platform/whatsapp", Caller.Platform);
        AddConversationCases(cases, $"{root}/customers", Caller.Business, "whatsapp.customer-chat", "whatsapp.customer-message", "member");
        AddConversationCases(cases, $"{root}/internal", Caller.Business, "whatsapp.internal-chat", "whatsapp.internal-message", "member");

        AddWhatsAppAgentCases(cases, root, "customers", "customer");
        AddWhatsAppAgentCases(cases, root, "internal", "internal");
        foreach (var action in new[] { "dismiss", "review" })
            cases[$"POST {root}/unanswered-topics/{{id:guid}}/{action}"] = Foreign(world => Business(
                $"{root}/unanswered-topics/{world.B("whatsapp.unanswered-topic")}/{action}", new { version = 1 }));
        AddConversationCases(cases, "/api/platform/whatsapp", Caller.Platform, "whatsapp.customer-chat", "whatsapp.customer-message", "operator");
        cases["GET /api/platform/whatsapp/templates/{id:guid}"] = Foreign(w => Platform($"/api/platform/whatsapp/templates/{w.B("whatsapp.template")}"));
        cases["DELETE /api/platform/whatsapp/templates/{id:guid}"] = Foreign(w => Platform($"/api/platform/whatsapp/templates/{w.B("whatsapp.template")}?version=1"));
        cases["GET /api/me/whatsapp/conversations/{id:guid}"] = Foreign(w => Consumer($"/api/me/whatsapp/conversations/{w.B("whatsapp.link")}"));
        cases["DELETE /api/me/whatsapp/conversations/{id:guid}/link"] = Foreign(w => Consumer($"/api/me/whatsapp/conversations/{w.B("whatsapp.link")}/link"));
        cases["GET /api/me/whatsapp/conversations/{id:guid}/assistant"] = Foreign(w => Consumer($"/api/me/whatsapp/conversations/{w.B("whatsapp.link")}/assistant"));
        cases["PUT /api/me/whatsapp/conversations/{id:guid}/assistant"] = Foreign(
            w => Consumer($"/api/me/whatsapp/conversations/{w.B("whatsapp.link")}/assistant", new { allowed = true, noticeVersion = "1" }),
            w => Consumer($"/api/me/whatsapp/conversations/{w.B("whatsapp.link")}/assistant", new { allowed = false, noticeVersion = (string?)null }));
        cases[$"GET {root}/members/{{memberid:guid}}/assistant"] = Foreign(w => Business($"{root}/members/{w.B("member")}/assistant"));
        cases[$"DELETE {root}/members/{{memberid:guid}}/assistant"] = Foreign(w => Business($"{root}/members/{w.B("member")}/assistant"));
        foreach (var path in new[] { "/code", "/link" })
            cases[$"POST /api/me/whatsapp/chats/{{linkid:guid}}{path}"] =
                Shared("E21 K1 publica un 501 sin leer identificadores. B17 prueba los vínculos ajenos al conectar los servicios.");
    }

    private static void AddTeamCases(Dictionary<string, RouteCase> cases, string root, Caller caller)
    {
        cases[$"GET {root}/teams/{{id:guid}}"] = Foreign(w => new Probe(caller, $"{root}/teams/{w.B("whatsapp.team")}"));
        cases[$"PUT {root}/teams/{{id:guid}}"] = Foreign(w => new Probe(caller, $"{root}/teams/{w.B("whatsapp.team")}",
            new { name = "Matriz", memberIds = Array.Empty<Guid>(), notifyAfterMinutes = (int?)null, version = 1 }));
        cases[$"DELETE {root}/teams/{{id:guid}}"] = Foreign(w => new Probe(caller, $"{root}/teams/{w.B("whatsapp.team")}?version=1"));
    }

    private static void AddAssistantDirectoryCases(Dictionary<string, RouteCase> cases, string root)
    {
        var agents = root + "/assistant/agents";
        string Active(World world) => $"{agents}/{world.B("whatsapp.agent")}";
        string Inactive(World world) => $"{agents}/{world.B("whatsapp.inactive-agent")}";
        var inboxLimits = new ConversationAgentInboxLimits(240, 1, 1, null);
        cases[$"GET {agents}/{{id:guid}}"] = Foreign(w => Business(Active(w)));
        cases[$"PUT {agents}/{{id:guid}}"] = Foreign(w => Business(Active(w),
            new { cases = Array.Empty<object>(), limits = new ConversationAgentLimits(inboxLimits, inboxLimits), version = 1 }));
        cases[$"POST {agents}/{{id:guid}}/deactivation"] = Foreign(w => Business(Active(w) + "/deactivation", new { version = 1 }));
        cases[$"POST {agents}/{{id:guid}}/reactivation"] = Foreign(w => Business(Inactive(w) + "/reactivation", new { version = 1 }));
        cases[$"POST {agents}/{{id:guid}}/test"] = Foreign(w => Business(Active(w) + "/test",
            new { inbox = nameof(WhatsAppInbox.Customers), messages = new[] { "Hola" } }));
        cases[$"PUT {root}/teams/{{id:guid}}/assistant"] = Foreign(w => Business($"{root}/teams/{w.B("whatsapp.team")}/assistant",
            new { assistantId = w.A("whatsapp.agent"), version = 1 }));
    }

    /// <summary>
    /// Las rutas de un chat: las de Plataforma prueban con el chat de una organización, que nunca ve. El traspaso va a una
    /// persona propia: un miembro en la organización, un operador en Plataforma.
    /// </summary>
    private static void AddConversationCases(Dictionary<string, RouteCase> cases, string root, Caller caller, string kind, string message,
        string person)
    {
        string Chat(World w) => $"{root}/conversations/{w.B(kind)}";
        cases[$"GET {root}/conversations/{{id:guid}}"] = Foreign(w => new Probe(caller, Chat(w)));
        cases[$"POST {root}/conversations/{{id:guid}}/take"] = Foreign(w => new Probe(caller, Chat(w) + "/take"));
        cases[$"POST {root}/conversations/{{id:guid}}/messages"] = Foreign(w => new Probe(caller, Chat(w) + "/messages", new { text = "Hola" }));
        cases[$"POST {root}/conversations/{{id:guid}}/notes"] = Foreign(w => new Probe(caller, Chat(w) + "/notes", new { text = "Nota" }));
        cases[$"POST {root}/conversations/{{id:guid}}/transfer"] = Foreign(w => new Probe(caller, Chat(w) + "/transfer",
            new { teamId = (Guid?)null, memberId = w.A(person), version = 1 }));
        cases[$"POST {root}/conversations/{{id:guid}}/templates"] = Foreign(w => new Probe(caller, Chat(w) + "/templates",
            new { templateId = Guid.CreateVersion7(), variables = Array.Empty<string>() }));
        cases[$"GET {root}/conversations/{{id:guid}}/template-options"] = Foreign(w => new Probe(caller, Chat(w) + "/template-options"));
        cases[$"GET {root}/conversations/{{id:guid}}/transfer-options/people"] = Foreign(w => new Probe(caller, Chat(w) + "/transfer-options/people"));
        cases[$"GET {root}/conversations/{{id:guid}}/transfer-options/teams"] = Foreign(w => new Probe(caller, Chat(w) + "/transfer-options/teams"));
        cases[$"POST {root}/conversations/{{id:guid}}/messages/{{messageid:guid}}/review"] = Foreign(
            w => new Probe(caller, Chat(w) + $"/messages/{w.B(message)}/review"));
        cases[$"POST {root}/conversations/{{id:guid}}/attachments"] = Foreign(
            w => new Probe(caller, Chat(w) + "/attachments", ChatFileForm()));
        foreach (var variant in new[] { "content", "thumbnail" })
            cases[$"GET {root}/conversations/{{id:guid}}/files/{{fileid:guid}}/{variant}"] = Foreign(
                w => new Probe(caller, $"{Chat(w)}/files/{w.B(kind + "-file")}/{variant}"));
        if (caller == Caller.Business)
        {
            cases[$"GET {root}/conversations/{{id:guid}}/forms"] = Foreign(w => new Probe(caller, Chat(w) + "/forms"));
            cases[$"POST {root}/conversations/{{id:guid}}/forms"] = Foreign(w => new Probe(caller, Chat(w) + "/forms",
                new { definitionId = Guid.CreateVersion7(), versionId = Guid.CreateVersion7() }));
        }
    }

    static partial void AddWhatsAppSeed(List<Func<World, Task>> seeds) => seeds.Add(SeedWhatsAppAsync);


    private static void AddWhatsAppAgentCases(Dictionary<string, RouteCase> cases, string root, string inbox, string key)
    {
        var prefix = $"{root}/{inbox}/conversations";
        string Chat(World world) => $"{prefix}/{world.B($"whatsapp.{key}-chat")}";
        string OwnChat(World world) => $"{prefix}/{world.A($"whatsapp.{key}-chat")}";
        string Action(World world) => $"/actions/{world.B($"whatsapp.{key}-action")}";
        cases[$"GET {prefix}/{{id:guid}}/actions/{{actionid:guid}}"] = Foreign(
            world => Business(Chat(world) + Action(world)), world => Business(OwnChat(world) + Action(world)));
        foreach (var operation in new[] { "assistant-mode", "pin", "resolve" })
            cases[$"POST {prefix}/{{id:guid}}/{operation}"] = Foreign(world => Business(Chat(world) + "/" + operation,
                new { pinned = true, version = 1 }));
        foreach (var operation in new[] { "send", "dismiss" })
        {
            string Suggestion(World world) => $"/suggestions/{world.B($"whatsapp.{key}-suggestion")}/{operation}";
            cases[$"POST {prefix}/{{id:guid}}/suggestions/{{suggestionid:guid}}/{operation}"] = Foreign(
                world => Business(Chat(world) + Suggestion(world)), world => Business(OwnChat(world) + Suggestion(world)));
        }
    }

    /// <summary>
    /// Los datos de WhatsApp de B, sembrados directo: un número conectado (con su evento de seguridad), una plantilla, un
    /// contacto con su chat, un chat interno, un equipo, una difusión programada lejos y el vínculo del chat con la persona.
    /// </summary>
    private static async Task SeedWhatsAppAsync(World world)
    {
        var factory = world.Factory;
        await WhatsAppAttentionJourney.EnableAsync(factory, world.OrganizationA, Ct);
        await WhatsAppAttentionJourney.EnableAsync(factory, world.OrganizationB, Ct);
        var nowUtc = factory.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var number = PhoneNumber.Create(WhatsAppAttentionJourney.NewPhone()).Value;
        var channel = WhatsAppChannel.Connect(world.OrganizationB, null, WhatsAppAttentionJourney.NewNumberId(),
            "waba" + Guid.NewGuid().ToString("N")[..12], number, world.OrganizationMark, false, false,
            WhatsAppChannelSource.Signup, "America/Argentina/Buenos_Aires", nowUtc);
        await SaveAsync(world, null, (services, db) =>
        {
            db.Add(channel);
            services.GetRequiredService<ISecurityEventRepository>().Add(SecurityEvent.ForTenantFeatures(AuditActorKind.System,
                Guid.Empty, world.OrganizationB, "Matriz de aislamiento", nowUtc));
        });

        var customerPhone = PhoneNumber.Create(WhatsAppAttentionJourney.NewPhone()).Value;
        var template = WhatsAppTemplate.Create(world.OrganizationMark, "es-AR", WhatsAppTemplateCategory.Utility, "Hola", []);
        var customer = WhatsAppCustomer.Create(customerPhone, nowUtc);
        customer.Rename(world.OrganizationMark);
        var team = WhatsAppTeam.Create(world.OrganizationMark, WhatsAppInbox.Customers, null, []);
        var customerChat = WhatsAppChat.ForCustomer(channel.Id, customerPhone, customer.Id, nowUtc);
        var internalChat = WhatsAppChat.ForMember(channel.Id, PhoneNumber.Create(WhatsAppAttentionJourney.NewPhone()).Value,
            world.OwnerB.UserId, nowUtc);
        var broadcast = WhatsAppBroadcast.Create(world.OrganizationMark, template.Id, template.Name, [],
            WhatsAppAudienceKind.AllAccepting, null, nowUtc.AddDays(30), 1, new Money(0m, CurrencyCode.Create("USD").Value));
        var link = WhatsAppConversationLink.Create(world.PersonalB, customerChat.Id, world.OwnerB.UserId, world.PersonMark,
            "Organización " + world.OrganizationMark, number.Value, nowUtc);
        // Un mensaje en cada chat, para revisar uno ajeno con su id real.
        var customerNote = WhatsAppChatMessage.Note(customerChat.Id, world.OwnerB.UserId, null, "Nota", nowUtc);
        var internalNote = WhatsAppChatMessage.Note(internalChat.Id, world.OwnerB.UserId, null, "Nota", nowUtc);
        await SaveAsync(world, world.OrganizationB, (_, db) => db.AddRange(template, customer, team, customerChat, internalChat, broadcast));
        await SaveAsync(world, world.OrganizationB, (_, db) => db.AddRange(customerNote, internalNote));
        world.Foreign["whatsapp.customer-chat-file"] = await SeedWhatsAppFileAsync(world, customerChat.Id, nowUtc);
        world.Foreign["whatsapp.internal-chat-file"] = await SeedWhatsAppFileAsync(world, internalChat.Id, nowUtc);
        // El vínculo es compartido: se guarda desde la organización, con el acceso clasificado.
        await SaveAsync(world, world.OrganizationB, (_, db) => db.Add(link), TenantKind.Business);

        world.Foreign["whatsapp.number"] = channel.Id;
        world.Foreign["whatsapp.template"] = template.Id;
        world.Foreign["whatsapp.contact"] = customer.Id;
        world.Foreign["whatsapp.team"] = team.Id;
        world.Foreign["whatsapp.customer-chat"] = customerChat.Id;
        world.Foreign["whatsapp.internal-chat"] = internalChat.Id;
        world.Foreign["whatsapp.customer-message"] = customerNote.Id;
        world.Foreign["whatsapp.internal-message"] = internalNote.Id;
        world.Foreign["whatsapp.broadcast"] = broadcast.Id;
        world.Foreign["whatsapp.link"] = link.Id;

        await SeedAgentChatsAsync(world, nowUtc, customerChat.Id, internalChat.Id);
        await SeedAssistantDirectoryAsync(world);
        world.OpenDoors.AddRange([(Caller.Business, "/api/organization/whatsapp/numbers"), (Caller.Consumer, "/api/me/whatsapp/conversations")]);
        world.SeededTables.AddRange(["identity.WhatsAppChannels", "tenant.WhatsAppChats", "tenant.WhatsAppCustomers",
            "tenant.WhatsAppBroadcasts", "engagement.WhatsAppConversationLinks", "tenant.WhatsAppChatMessages", "tenant.WhatsAppChatFiles",
            "tenant.AssistantAgents", "tenant.WhatsAppTeams"]);
    }

    private static async Task SeedAssistantDirectoryAsync(World world)
    {
        const string agents = "/api/organization/whatsapp/assistant/agents";
        var own = world.Client(Caller.Business);
        var foreign = world.ForeignClients[Caller.Business];
        world.Own["whatsapp.agent"] = await CreatedIdAsync(own, agents, new { name = "Asistente propio de matriz" }, "id");
        world.Foreign["whatsapp.agent"] = await CreatedIdAsync(foreign, agents, new { name = world.OrganizationMark + " activo" }, "id");
        var inactive = await CreatedIdAsync(foreign, agents, new { name = world.OrganizationMark + " inactivo" }, "id");
        world.Foreign["whatsapp.inactive-agent"] = inactive;
        var endpoint = $"{agents}/{inactive}";
        var (detailStatus, body) = await SendAsync(foreign, "GET", endpoint, null);
        Assert.Equal(HttpStatusCode.OK, detailStatus);
        using var detail = JsonDocument.Parse(body);
        var version = detail.RootElement.GetProperty("version").GetUInt32();
        var (deactivated, _) = await SendAsync(foreign, "POST", endpoint + "/deactivation", new { version });
        Assert.Equal(HttpStatusCode.OK, deactivated);
        world.OpenDoors.Add((Caller.Business, $"{agents}/{world.A("whatsapp.agent")}"));
    }

    private static async Task SeedAgentChatsAsync(World world, DateTime nowUtc, Guid foreignCustomer, Guid foreignInternal)
    {
        var ownChannel = WhatsAppChannel.Connect(world.OrganizationA, null, WhatsAppAttentionJourney.NewNumberId(),
            "waba" + Guid.NewGuid().ToString("N")[..12], PhoneNumber.Create(WhatsAppAttentionJourney.NewPhone()).Value,
            "Matriz propia", false, false, WhatsAppChannelSource.Signup, "America/Argentina/Buenos_Aires", nowUtc);
        await SaveAsync(world, null, (services, db) =>
        {
            db.Add(ownChannel);
            services.GetRequiredService<ISecurityEventRepository>().Add(SecurityEvent.ForTenantFeatures(AuditActorKind.System,
                Guid.Empty, world.OrganizationA, "Matriz de aislamiento", nowUtc));
        });
        var contactPhone = PhoneNumber.Create(WhatsAppAttentionJourney.NewPhone()).Value;
        var contact = WhatsAppCustomer.Create(contactPhone, nowUtc);
        var customers = WhatsAppChat.ForCustomer(ownChannel.Id, contactPhone, contact.Id, nowUtc);
        var internals = WhatsAppChat.ForMember(ownChannel.Id, PhoneNumber.Create(WhatsAppAttentionJourney.NewPhone()).Value,
            world.OwnerA.UserId, nowUtc);
        await SaveAsync(world, world.OrganizationA, (_, db) => db.AddRange(contact, customers, internals));
        world.Own["whatsapp.customer-chat"] = customers.Id;
        world.Own["whatsapp.internal-chat"] = internals.Id;

        var topic = new WhatsAppUnansweredTopic(world.OrganizationMark, "Tema de la organización B", nowUtc);
        await SaveAsync(world, world.OrganizationB, (_, db) =>
        {
            db.Add(topic);
            foreach (var (label, chatId) in new[] { ("customer", foreignCustomer), ("internal", foreignInternal) })
            {
                var action = WhatsAppAssistantAction.Decide(chatId, Guid.CreateVersion7(), 0, "AnswerFromKnowledge", null, null, "{}", nowUtc);
                var suggestion = WhatsAppAssistantAction.SuggestForm(chatId, Guid.CreateVersion7(), 0, "OperatorFormSuggestion",
                    Guid.CreateVersion7(), "{}", nowUtc);
                db.AddRange(action, suggestion);
                world.Foreign[$"whatsapp.{label}-action"] = action.Id;
                world.Foreign[$"whatsapp.{label}-suggestion"] = suggestion.Id;
            }
        });
        world.Foreign["whatsapp.unanswered-topic"] = topic.Id;
        world.SeededTables.AddRange(["tenant.WhatsAppAssistantActions", "tenant.WhatsAppUnansweredTopics"]);
    }

    private static MultipartFormDataContent ChatFileForm()
    {
        var photo = new ByteArrayContent(ContractExamplePhoto.Create());
        photo.Headers.ContentType = new MediaTypeHeaderValue(FileMediaTypes.Png);
        return new MultipartFormDataContent { { photo, "file", "matriz.png" } };
    }

    private static async Task<Guid> SeedWhatsAppFileAsync(World world, Guid chatId, DateTime nowUtc)
    {
        await using var scope = world.Factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(world.OrganizationB);
        var db = services.GetRequiredService<ApplicationDbContext>();
        var message = WhatsAppChatMessage.Inbound(chatId, "wamid.matrix." + Guid.NewGuid().ToString("N"), null, WhatsAppMediaKind.Image, nowUtc);
        return await ContractExamplePhoto.StoreAsync(services, WhatsAppChatMediaPolicy.Use, "archivo.png",
            id => db.AddRange(message, WhatsAppChatFile.Outbound(message, id)), Ct);
    }

    private static async Task SaveAsync(World world, Guid? tenantId, Action<IServiceProvider, ApplicationDbContext> add,
        TenantKind? kind = null)
    {
        using var scope = world.Factory.Services.CreateScope();
        var services = scope.ServiceProvider;
        if (kind is { } classified && tenantId is { } accessed)
            services.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(accessed, classified);
        using var tenant = kind is null && tenantId is { } id ? services.GetRequiredService<ITenantScope>().Enter(id) : null;
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            add(services, services.GetRequiredService<ApplicationDbContext>());
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess);
    }
}

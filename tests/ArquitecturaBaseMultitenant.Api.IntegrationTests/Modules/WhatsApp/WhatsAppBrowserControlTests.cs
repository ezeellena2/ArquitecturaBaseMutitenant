using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.WhatsAppBrowser;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Legal;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>Control privado contra outbox cifrado y tickets persistidos reales; ningún cambio alcanza otro escenario.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class WhatsAppBrowserControlTests(ApiFactory factory) : IAsyncLifetime
{
    // Conecta el número de Plataforma desde la configuración: empieza sin el de otra prueba y no se lo deja a las
    // siguientes.
    public async ValueTask InitializeAsync() => await PlatformWhatsAppNumberReset.DisconnectAsync(factory, Ct);

    public async ValueTask DisposeAsync() => await PlatformWhatsAppNumberReset.DisconnectAsync(factory, Ct);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Ciphertext_read_filters_destination_and_scenario_cursor()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 10, 9, 12, 0, 0, TimeSpan.Zero));
        await using var app = factory.WithWebHostBuilder(builder => builder
            .UseSetting("WhatsApp:PhoneNumberId", WhatsAppBrowserControl.NumberId)
            .UseSetting("WhatsApp:AccessToken", "browser-fixture-token")
            .UseSetting("WhatsApp:AppSecret", WhatsAppBrowserControl.AppSecret)
            .UseSetting("WhatsApp:VerifyToken", "browser-fixture-verify")
            .UseSetting("WhatsApp:ProcessInboundInBackground", "false")
            .ConfigureServices(services => services.AddSingleton<TimeProvider>(clock)).ConfigureLogging(logging => logging.ClearProviders()));
        using var client = app.CreateClient();
        await EnqueueAsync(app.Services, "+5491134567880", "111111");
        clock.Advance(TimeSpan.FromSeconds(1));
        var control = new WhatsAppBrowserControl(app.Services);
        var request = new WhatsAppBrowserRequest("begin", "outbox", "+5491134567880");
        await control.ExecuteAsync(request, client, Ct);
        await Assert.ThrowsAsync<InvalidOperationException>(() => control.ExecuteAsync(request with { Kind = "code" }, client, Ct));
        await EnqueueAsync(app.Services, request.Phone, "222222");
        clock.Advance(TimeSpan.FromSeconds(1));
        await EnqueueAsync(app.Services, "+5491134567881", "333333");
        var reply = JsonSerializer.SerializeToElement(await control.ExecuteAsync(request with { Kind = "code" }, client, Ct));
        Assert.Equal("222222", reply.GetProperty("proof").GetString());
    }

    [Fact]
    public async Task Expiring_a_ticket_requires_the_exact_hash_current_owner_and_cursor()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 10, 9, 13, 0, 0, TimeSpan.Zero));
        await using var app = factory.WithWebHostBuilder(builder => builder.ConfigureServices(services => services.AddSingleton<TimeProvider>(clock)).ConfigureLogging(logging => logging.ClearProviders()));
        using var client = app.CreateClient();
        var control = new WhatsAppBrowserControl(app.Services);
        var request = new WhatsAppBrowserRequest("begin", "ticket", "+5491134567882");
        var tokens = app.Services.GetRequiredService<ISecureTokenGenerator>();
        var oldToken = tokens.Generate(); var ownToken = tokens.Generate(); var otherToken = tokens.Generate();
        await PrepareTicketAsync(app.Services, request.Phone, oldToken, clock.GetUtcNow().UtcDateTime);
        clock.Advance(TimeSpan.FromSeconds(1));
        await control.ExecuteAsync(request, client, Ct);
        await PrepareTicketAsync(app.Services, request.Phone, ownToken, clock.GetUtcNow().UtcDateTime);
        await PrepareTicketAsync(app.Services, "+5491134567883", otherToken, clock.GetUtcNow().UtcDateTime);
        await Assert.ThrowsAsync<InvalidOperationException>(() => control.ExecuteAsync(request with { Kind = "expireTicket", Ticket = oldToken }, client, Ct));
        await Assert.ThrowsAsync<InvalidOperationException>(() => control.ExecuteAsync(request with { Kind = "expireTicket", Ticket = otherToken }, client, Ct));
        await control.ExecuteAsync(request with { Kind = "expireTicket", Ticket = ownToken }, client, Ct);
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var hash = scope.ServiceProvider.GetRequiredService<ISecureTokenGenerator>();
        var ownHash = hash.Hash(ownToken); var otherHash = hash.Hash(otherToken); var oldHash = hash.Hash(oldToken);
        Assert.True(await db.AccountDeletionCancelTickets.AnyAsync(ticket => ticket.TokenHash == ownHash && ticket.ExpiresAtUtc < clock.GetUtcNow().UtcDateTime, Ct));
        Assert.Equal(2, await db.AccountDeletionCancelTickets.CountAsync(ticket => (ticket.TokenHash == otherHash || ticket.TokenHash == oldHash) && ticket.ExpiresAtUtc > clock.GetUtcNow().UtcDateTime, Ct));
    }

    [Fact]
    public async Task Organization_controls_drive_the_bot_with_the_real_worker_and_a_note_never_leaves()
    {
        await using var host = WhatsAppAttentionJourney.Host(factory, new FakeGraph(),
            settings: new Dictionary<string, string> { ["WhatsApp:AppSecret"] = WhatsAppBrowserControl.AppSecret });
        using var owner = WhatsAppAttentionJourney.Client(host);
        var (_, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        using var person = WhatsAppAttentionJourney.Client(host);
        const string phone = "+5491134567870";
        await VerifyPhoneAsync(host.Services, (await AccountJourney.RegisterAsync(host, person, Ct)).UserId, phone);
        using var webhook = WhatsAppAttentionJourney.Client(host);
        var control = new WhatsAppBrowserControl(host.Services);
        var request = new WhatsAppBrowserRequest("begin", "org-e11", phone);
        await control.ExecuteAsync(request, webhook, Ct);
        await Assert.ThrowsAsync<InvalidOperationException>(() => control.ExecuteAsync(request with { Kind = "orgInbound", Text = "Hola" }, webhook, Ct));

        var number = Json(await control.ExecuteAsync(request with { Kind = "orgNumber", TenantId = tenantId }, webhook, Ct)).GetProperty("numberId").GetGuid();
        Assert.Equal(number, Json(await control.ExecuteAsync(request with { Kind = "orgNumber", TenantId = tenantId }, webhook, Ct)).GetProperty("numberId").GetGuid());
        await Assert.ThrowsAsync<InvalidOperationException>(() => control.ExecuteAsync(request with { Kind = "orgNumber", TenantId = Guid.CreateVersion7() }, webhook, Ct));
        var numbers = await WhatsAppAttentionJourney.JsonAsync(await owner.GetAsync("/api/organization/whatsapp/numbers", Ct), Ct);
        Assert.Equal("Connected", Assert.Single(numbers.GetProperty("numbers").GetProperty("items").EnumerateArray(), row => row.GetProperty("id").GetGuid() == number)
            .GetProperty("status").GetString());

        Assert.Equal(200, Json(await control.ExecuteAsync(request with { Kind = "orgInbound", Text = "Hola" }, webhook, Ct)).GetProperty("status").GetInt32());
        var welcome = Json(await control.ExecuteAsync(request with { Kind = "orgProcess" }, webhook, Ct));
        // Atiende a toda hora: la bienvenida y, en el mismo turno, la oferta de vincular la cuenta (sin menú).
        Assert.Equal(2, welcome.GetProperty("text").GetString()!.Split(Turn).Length);
        Assert.Empty(welcome.GetProperty("list").EnumerateArray());
        Assert.Equal([BotButtons.LinkAccount], welcome.GetProperty("buttons").EnumerateArray().Select(button => button.GetProperty("id").GetString()));

        var choice = request with { Kind = "orgInbound", Reply = new WhatsAppBrowserReply("button", BotButtons.LinkAccount) };
        Assert.Equal(200, Json(await control.ExecuteAsync(choice, webhook, Ct)).GetProperty("status").GetInt32());
        var linked = Json(await control.ExecuteAsync(request with { Kind = "orgProcess" }, webhook, Ct));
        Assert.Single(linked.GetProperty("text").GetString()!.Split(Turn));
        Assert.Empty(linked.GetProperty("buttons").EnumerateArray());

        var rows = await WhatsAppAttentionJourney.JsonAsync(await owner.GetAsync("/api/organization/whatsapp/customers/conversations", Ct), Ct);
        var conversation = Assert.Single(rows.GetProperty("conversations").GetProperty("items").EnumerateArray()).GetProperty("id").GetGuid();
        var path = $"/api/organization/whatsapp/customers/conversations/{conversation}";
        using (var note = await WhatsAppAttentionJourney.PostAsync(owner, path + "/notes", new { text = "Solo para el equipo" }, Ct))
            Assert.Equal(HttpStatusCode.Created, note.StatusCode);
        using (var answer = await WhatsAppAttentionJourney.PostAsync(owner, path + "/messages", new { text = "Te respondo" }, Ct))
            Assert.Equal(HttpStatusCode.Created, answer.StatusCode);
        var outbound = Json(await control.ExecuteAsync(request with { Kind = "orgOutbound" }, webhook, Ct)).EnumerateArray().ToArray();
        // Bienvenida, oferta, «listo» y la respuesta; la nota no salió y nada trae texto.
        Assert.Equal(["Text", "Text", "Text", "Text"], outbound.Select(row => row.GetProperty("kind").GetString()));
        Assert.All(outbound, row => Assert.Equal(["kind", "status"], row.EnumerateObject().Select(property => property.Name)));

        // Otro escenario no ve este número; los pedidos mal armados no llegan a ejecutarse.
        var other = new WhatsAppBrowserRequest("begin", "org-other", "+5491134567871");
        await control.ExecuteAsync(other, webhook, Ct);
        await Assert.ThrowsAsync<InvalidOperationException>(() => control.ExecuteAsync(other with { Kind = "orgProcess" }, webhook, Ct));
        // Otra organización conecta el número de otro escenario: cada escenario tiene su cuenta de Meta, que tiene una sola dueña.
        using var otherOwner = WhatsAppAttentionJourney.Client(host);
        var (_, otherTenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, otherOwner, Ct);
        var otherNumber = Json(await control.ExecuteAsync(other with { Kind = "orgNumber", TenantId = otherTenantId }, webhook, Ct))
            .GetProperty("numberId").GetGuid();
        Assert.NotEqual(number, otherNumber);
        Assert.False((request with { Kind = "orgInbound", Text = "Hola", Reply = choice.Reply }).IsValid());
        Assert.False((request with { Kind = "orgInbound", Text = new string('a', 201) }).IsValid());
        Assert.False((request with { Kind = "orgInbound", Text = "dos\nlíneas" }).IsValid());
        Assert.False((request with { Kind = "orgInbound", Reply = new WhatsAppBrowserReply("list", BotButtons.LinkAccount) }).IsValid());
        Assert.False((request with { Kind = "orgNumber", Scenario = new string('s', 41), TenantId = tenantId }).IsValid());
        Assert.False((request with { Kind = "orgProcess", Text = "Hola" }).IsValid());
    }

    [Theory]
    [InlineData("e18-chat-image")]
    [InlineData("foto-ftr-7341")]
    public async Task Walkthrough_stores_the_photo_through_the_dedicated_listener_after_draining_the_webhook(string scenario)
    {
        await using var host = factory.WithWebHostBuilder(builder =>
        {
            RecorridoWhatsAppModule.Configure(builder);
            builder.ConfigureLogging(logging => logging.ClearProviders());
        });
        using var owner = WhatsAppAttentionJourney.Client(host);
        using var webhook = WhatsAppAttentionJourney.Client(host);
        var (_, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        var control = new WhatsAppBrowserControl(host.Services);
        var request = new WhatsAppBrowserRequest("begin", scenario, "+5491134567872");
        await control.ExecuteAsync(request, webhook, Ct);
        var number = Json(await control.ExecuteAsync(request with { Kind = "orgNumber", TenantId = tenantId }, webhook, Ct));
        Assert.False(number.GetProperty("photosEnabled").GetBoolean());
        var accepted = Json(await control.ExecuteAsync(request with { Kind = "orgInboundPhoto" }, webhook, Ct));
        Assert.Equal(200, accepted.GetProperty("status").GetInt32());
        await control.ExecuteAsync(request with { Kind = "orgProcess" }, webhook, Ct);

        const string conversations = "/api/organization/whatsapp/customers/conversations";
        var rows = await owner.GetFromJsonAsync<JsonElement>(conversations, Ct);
        var chatId = Assert.Single(rows.GetProperty("conversations").GetProperty("items").EnumerateArray()).GetProperty("id").GetGuid();
        var path = $"{conversations}/{chatId:D}";
        JsonElement attachment = default;
        for (var attempt = 0; attempt < 60; attempt++)
        {
            var detail = await owner.GetFromJsonAsync<JsonElement>(path, Ct);
            var image = Assert.Single(detail.GetProperty("messages").GetProperty("items").EnumerateArray(),
                message => message.TryGetProperty("file", out var file) && file.ValueKind == JsonValueKind.Object
                    && file.GetProperty("kind").GetString() == "Image");
            attachment = image.GetProperty("file");
            if (attachment.GetProperty("state").GetString() != "Pending") break;
            await Task.Delay(200, Ct);
        }

        Assert.Equal("Stored", attachment.GetProperty("state").GetString());
        Assert.EndsWith(".png", attachment.GetProperty("name").GetString(), StringComparison.Ordinal);
        var fileId = attachment.GetProperty("id").GetGuid();
        using var original = await owner.GetAsync($"{path}/files/{fileId:D}/content", Ct);
        Assert.Equal(HttpStatusCode.OK, original.StatusCode);
        Assert.Equal("image/png", original.Content.Headers.ContentType?.MediaType);
        var bytes = await original.Content.ReadAsByteArrayAsync(Ct);
        Assert.Equal(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }, bytes[..8]);
        var isReceipt = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)) ==
            "4197547E0DD351155A9910E32EBFF0B8630E57A18EB3A45BD9254AA61E187E25";
        Assert.Equal(scenario == "foto-ftr-7341", isReceipt);
    }

    private const string Turn = "\n\n";

    private static JsonElement Json(object reply) => JsonSerializer.SerializeToElement(reply);

    private static async Task VerifyPhoneAsync(IServiceProvider services, Guid userId, string phone)
    {
        await using var scope = services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            var method = LoginMethod.CreatePhone(userId, PhoneNumber.Create(phone).Value);
            method.Verify(scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime);
            scope.ServiceProvider.GetRequiredService<ILoginMethodRepository>().Add(method);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
    }

    private static async Task EnqueueAsync(IServiceProvider services, string phone, string code)
    {
        await using var scope = services.CreateAsyncScope();
        var provider = scope.ServiceProvider;
        await provider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(ct =>
        {
            var nowUtc = provider.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
            provider.GetRequiredService<IOutbox>().Enqueue("whatsapp",
                JsonSerializer.Serialize(new { To = phone, TemplateName = "codigo_ingreso", BodyParameters = new[] { code } }),
                options: new OutboxEnqueueOptions(DiscardAfterUtc: nowUtc.AddMinutes(10)));
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
    }

    private static async Task PrepareTicketAsync(IServiceProvider services, string phone, string token, DateTime nowUtc)
    {
        await using var scope = services.CreateAsyncScope();
        var provider = scope.ServiceProvider;
        await provider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            var db = provider.GetRequiredService<ApplicationDbContext>();
            var userId = await db.LoginMethods.Where(method => method.Type == LoginMethodType.Phone && method.Value == phone).Select(method => (Guid?)method.UserId).SingleOrDefaultAsync(ct);
            if (userId is null)
            {
                userId = (await provider.GetRequiredService<IUserRepository>().CreateAsync(null, "es-AR", "UTC", ct)).Id;
                var method = LoginMethod.CreatePhone(userId.Value, PhoneNumber.Create(phone).Value); method.Verify(nowUtc);
                provider.GetRequiredService<ILoginMethodRepository>().Add(method);
            }
            db.AccountDeletionCancelTickets.Add(AccountDeletionCancelTicket.Issue(userId.Value, provider.GetRequiredService<ISecureTokenGenerator>().Hash(token), nowUtc, "/login/enlace"));
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
    }
}

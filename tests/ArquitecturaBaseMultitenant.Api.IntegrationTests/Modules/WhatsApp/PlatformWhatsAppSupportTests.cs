using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using static ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp.PlatformWhatsAppBotTests;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>H7. Desde el webhook hasta Consultas con un destino privado simulado, sin acceso a Meta.</summary>
public sealed class PlatformWhatsAppSupportTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string BotPath = "/api/platform/whatsapp/bot";
    private const string Chats = "/api/platform/whatsapp/conversations";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Only_the_current_choice_starts_and_the_inbox_never_receives_the_private_body_or_photo()
    {
        var number = WhatsAppAttentionJourney.NewNumberId();
        var intake = new Intake();
        await using var original = WhatsAppAttentionJourney.Host(factory, new FakeGraph(), settings: new Dictionary<string, string>
        {
            ["WhatsApp:PhoneNumberId"] = number,
            ["WhatsApp:AccessToken"] = "configured-token",
        });
        await using var host = original.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.RemoveAll<IServiceRequestIntake>().AddSingleton<IServiceRequestIntake>(intake)));
        using var manager = await OperatorAsync(host);
        using var attendant = await OperatorAsync(host, PlatformPermissions.WhatsApp.Attend);
        using var client = WhatsAppAttentionJourney.Client(host);
        var menu = await ConfigureAsync(manager);
        var id = menu.GetProperty("menu")[1].GetProperty("id").GetGuid();
        var person = WhatsAppAttentionJourney.NewPhone();
        var owner = await VerifiedPhoneAccountAsync(host, person, TimeProvider.System.GetUtcNow().AddMinutes(-1).UtcDateTime);
        await InboundAsync(host, client, number, person, new { type = "text", text = new { body = "soporte" } });
        Assert.Empty(intake.Accepted);
        var welcome = Assert.Single(await OutboxAsync(host, person));
        Assert.Equal(BotButtons.Option(PlatformWhatsAppBot.SignInOptionId), welcome.ListRows![0].Id);
        Assert.Equal(BotButtons.Option(id), welcome.ListRows[1].Id);
        await InboundAsync(host, client, number, person, Choice(BotButtons.Option(id)));
        var start = Assert.Single(intake.Accepted);
        Assert.True(start.Start && start.CanAdvance);
        Assert.Equal(owner, start.UserId);
        Assert.NotNull(start.MethodId);
        Assert.NotNull(start.VerifiedAtUtc);
        await PrivateMessagesAsync(host, client, number, person, intake);
        await TakenAsync(host, client, attendant, number, person, intake);
        await DisabledAsync(host, manager, client, number, menu, intake);
    }

    private static async Task<JsonElement> ConfigureAsync(HttpClient manager)
    {
        const string path = "/api/platform/whatsapp/number";
        var number = (await WhatsAppAttentionJourney.JsonAsync(await manager.GetAsync(path, Ct), Ct)).GetProperty("number");
        using var on = await manager.PutAsJsonAsync(path,
            new { consultationsEnabled = true, version = number.GetProperty("version").GetUInt32() }, Ct);
        Assert.Equal(HttpStatusCode.OK, on.StatusCode);
        using var saved = await manager.PutAsJsonAsync(BotPath, Bot([new { label = "Ayuda", action = "Support" }], 0), Ct);
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        var menu = await WhatsAppAttentionJourney.JsonAsync(saved, Ct);
        Assert.True(menu.GetProperty("supportAvailable").GetBoolean());
        return menu;
    }

    private static object Choice(string id) => new
    {
        type = "interactive",
        interactive = new { type = "list_reply", list_reply = new { id, title = "Ayuda" } },
    };

    private static async Task PrivateMessagesAsync(WebApplicationFactory<Program> host, HttpClient client, string number,
        string person, Intake intake)
    {
        var token = "sr:" + Guid.NewGuid().ToString("N");
        await InboundAsync(host, client, number, person, Choice(token));
        Assert.Equal(token, intake.Accepted[^1].ReplyId);
        var body = new { id = "wamid." + Guid.NewGuid().ToString("N"), type = "text", text = new { body = "Relato reservado" } };
        await InboundAsync(host, client, number, person, body);
        await InboundAsync(host, client, number, person, body);
        Assert.Equal(3, intake.Accepted.Count);
        Assert.NotNull(intake.Accepted[^1].EncryptedText);
        await InboundAsync(host, client, number, person, new
        {
            type = "image",
            image = new { id = "1234567890", mime_type = "image/jpeg", caption = "Foto reservada" },
        });
        Assert.Equal("1234567890", intake.Accepted[^1].MediaId);
        Assert.Single(intake.Accepted, input => input.Start);
        Assert.Equal(4, intake.Accepted.Select(input => input.MessageId).Distinct().Count());
    }

    private static async Task TakenAsync(WebApplicationFactory<Program> host, HttpClient client, HttpClient attendant,
        string number, string person, Intake intake)
    {
        var id = intake.Accepted[0].ChatId;
        using var taken = await attendant.PostAsync($"{Chats}/{id}/take", null, Ct);
        Assert.Equal(HttpStatusCode.OK, taken.StatusCode);
        await InboundAsync(host, client, number, person, new { type = "text", text = new { body = "Más datos reservados" } });
        Assert.False(intake.Accepted[^1].CanAdvance);
        Assert.Null(intake.Accepted[^1].EncryptedText);
        foreach (var path in new[] { Chats, $"{Chats}/{id}" })
        {
            using var response = await attendant.GetAsync(path, Ct);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var content = await response.Content.ReadAsStringAsync(Ct);
            Assert.DoesNotContain("reservad", content, StringComparison.OrdinalIgnoreCase);
        }
        await using var scope = host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var chat = await db.Set<PlatformWhatsAppChat>().SingleAsync(row => row.Id == id, Ct);
        Assert.Equal("Pedido de soporte", chat.LastMessagePreview);
        Assert.False(await db.Set<PlatformWhatsAppChatFile>().AnyAsync(row => row.ChatId == id, Ct));
        var messages = await db.Set<PlatformWhatsAppChatMessage>()
            .Where(row => row.ChatId == id && row.Direction == WhatsAppMessageDirection.Inbound).ToListAsync(Ct);
        Assert.Single(messages, row => row.Text == "soporte");
        Assert.Equal(5, messages.Count(row => row.Text == "Pedido de soporte" && row.MediaKind is null));
    }

    private static async Task DisabledAsync(WebApplicationFactory<Program> host, HttpClient manager, HttpClient client,
        string number, JsonElement menu, Intake intake)
    {
        intake.IsAvailable = false;
        var id = menu.GetProperty("menu")[1].GetProperty("id").GetGuid();
        var version = menu.GetProperty("version").GetUInt32();
        var current = await WhatsAppAttentionJourney.JsonAsync(await manager.GetAsync(BotPath, Ct), Ct);
        Assert.False(current.GetProperty("supportAvailable").GetBoolean());
        using var blocked = await manager.PutAsJsonAsync(BotPath, Bot([new { id, label = "Otra", action = "Support" }], version), Ct);
        Assert.Equal(HttpStatusCode.BadRequest, blocked.StatusCode);
        using var saved = await manager.PutAsJsonAsync(BotPath, Bot([new { id, label = "Ayuda", action = "Support" },
            new { label = "Días", action = "Reply", reply = "Lunes" }], version), Ct);
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        var other = WhatsAppAttentionJourney.NewPhone();
        await InboundAsync(host, client, number, other, new { type = "text", text = new { body = "Hola" } });
        var menuRows = Assert.Single(await OutboxAsync(host, other)).ListRows!;
        Assert.Equal(["Entrar a mi cuenta", "Días"], menuRows.Select(row => row.Title));
        await InboundAsync(host, client, number, other, Choice(BotButtons.Option(id)));
        Assert.Single(intake.Accepted, input => input.Start);
        await InboundAsync(host, client, number, other, Choice(menuRows[1].Id));
        Assert.Equal("Lunes", (await OutboxAsync(host, other))[^1].Body);
        var nextVersion = (await WhatsAppAttentionJourney.JsonAsync(saved, Ct)).GetProperty("version").GetUInt32();
        var oldReply = BotButtons.ParseOption(menuRows[1].Id);
        using var removed = await manager.PutAsJsonAsync(BotPath,
            Bot([new { id = oldReply, label = "Días", action = "Reply", reply = "Lunes" }], nextVersion), Ct);
        Assert.Equal(HttpStatusCode.OK, removed.StatusCode);
        intake.IsAvailable = true;
        var lastVersion = (await WhatsAppAttentionJourney.JsonAsync(removed, Ct)).GetProperty("version").GetUInt32();
        using var changed = await manager.PutAsJsonAsync(BotPath,
            Bot([new { id = oldReply, label = "Ayuda", action = "Support" }], lastVersion), Ct);
        Assert.Equal(HttpStatusCode.OK, changed.StatusCode);
        var latest = await WhatsAppAttentionJourney.JsonAsync(changed, Ct);
        Assert.NotEqual(oldReply, latest.GetProperty("menu")[1].GetProperty("id").GetGuid());
        await InboundAsync(host, client, number, other, Choice(menuRows[1].Id));
        Assert.Single(intake.Accepted, input => input.Start);
    }

    private sealed class Intake : IServiceRequestIntake
    {
        public bool IsAvailable { get; set; } = true;
        public List<ServiceRequestInput> Accepted { get; } = [];

        public Task<bool> TryAcceptAsync(ServiceRequestInput input, CancellationToken ct)
        {
            if (!input.Start && !Accepted.Exists(previous => previous.ChatId == input.ChatId)) return Task.FromResult(false);
            Accepted.Add(input);
            return Task.FromResult(true);
        }
    }
}

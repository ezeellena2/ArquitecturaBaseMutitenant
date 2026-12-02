using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Inbound;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>
/// D1 en el bot de Plataforma: sin medio de pago y pasado el cupo gratis del mes no manda nada, pero el pase a un equipo
/// queda igual. Base propia: el número y el bot de Plataforma son globales, y esta prueba cambia el bot.
/// </summary>
public sealed class PlatformWhatsAppBotQuotaTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Without_payment_past_the_free_quota_the_platform_bot_sends_nothing_but_still_routes_to_a_team()
    {
        var phoneNumberId = WhatsAppAttentionJourney.NewNumberId();
        await using var host = WhatsAppAttentionJourney.Host(factory, new FakeGraph(), settings: new Dictionary<string, string>
        {
            ["WhatsApp:PhoneNumberId"] = phoneNumberId,
            ["WhatsApp:AccessToken"] = "configured-token",
        });
        using var operatorClient = WhatsAppAttentionJourney.Client(host);
        var account = await AccountJourney.RegisterAsync(host, operatorClient, Ct);
        await PlatformOperators.GrantAsync(host.Services, account.UserId,
            [PlatformPermissions.WhatsApp.Manage, PlatformPermissions.WhatsApp.Attend], Ct);
        await AccountJourney.AuthorizeAsync(operatorClient, "platform", Ct);

        var number = (await WhatsAppAttentionJourney.JsonAsync(await operatorClient.GetAsync("/api/platform/whatsapp/number", Ct), Ct))
            .GetProperty("number");
        using (var on = await operatorClient.PutAsJsonAsync("/api/platform/whatsapp/number",
            new { consultationsEnabled = true, version = number.GetProperty("version").GetUInt32() }, Ct))
            Assert.Equal(HttpStatusCode.OK, on.StatusCode);
        using var team = await WhatsAppAttentionJourney.PostAsync(operatorClient, "/api/platform/whatsapp/teams",
            new { name = "Soporte", memberIds = new[] { account.UserId } }, Ct);
        Assert.Equal(HttpStatusCode.Created, team.StatusCode);
        var teamId = (await WhatsAppAttentionJourney.JsonAsync(team, Ct)).GetProperty("id").GetGuid();
        using var saved = await operatorClient.PutAsJsonAsync("/api/platform/whatsapp/bot", new
        {
            welcome = "Bienvenidos",
            outOfHours = "Estamos cerrados",
            schedule = new
            {
                timeZoneId = "America/Argentina/Buenos_Aires",
                days = Enum.GetValues<DayOfWeek>().Select(day => new { day = day.ToString(), from = "00:00:00", to = "23:59:59" }).ToArray(),
            },
            menu = new object[] { new { label = "Soporte", action = "Team", teamId } },
            version = 0u,
        }, Ct);
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        var supportOption = (await WhatsAppAttentionJourney.JsonAsync(saved, Ct)).GetProperty("menu")[1].GetProperty("id").GetGuid();

        // Meta rechaza un envío con 131042 y el número queda sin medio de pago; además ya gastó el cupo gratis del mes.
        using var anonymous = WhatsAppAttentionJourney.Client(host);
        using (var paymentFailed = await WhatsAppAttentionJourney.WebhookAsync(anonymous, WhatsAppAttentionJourney.Statuses(phoneNumberId,
            WhatsAppAttentionJourney.Status("wamid.pay." + Guid.NewGuid().ToString("N"), "failed", error: 131042)), Ct))
            Assert.Equal(HttpStatusCode.OK, paymentFailed.StatusCode);
        var missing = (await WhatsAppAttentionJourney.JsonAsync(await operatorClient.GetAsync("/api/platform/whatsapp/number", Ct), Ct))
            .GetProperty("number");
        Assert.Equal("PaymentMissing", missing.GetProperty("status").GetString());
        await WhatsAppAttentionJourney.SpendFreeServiceQuotaAsync(host.Services, missing.GetProperty("id").GetGuid(), Ct);

        var person = WhatsAppAttentionJourney.NewPhone();
        await InboundAsync(host, anonymous, phoneNumberId, person, new { type = "text", text = new { body = "Hola" } });
        await InboundAsync(host, anonymous, phoneNumberId, person, new
        {
            type = "interactive",
            interactive = new { type = "list_reply", list_reply = new { id = BotButtons.Option(supportOption), title = "Soporte" } },
        });

        await using var scope = host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var chat = await db.Set<PlatformWhatsAppChat>().AsNoTracking().SingleAsync(value => value.WaId == person, Ct);
        Assert.Equal(teamId, chat.TeamId);
        Assert.False(await db.Set<PlatformWhatsAppChatMessage>().AsNoTracking()
            .AnyAsync(value => value.ChatId == chat.Id && value.Direction == WhatsAppMessageDirection.Outbound, Ct));
        Assert.Empty(await OutboxAsync(host, person));
    }

    /// <summary>
    /// KAN-187: con las consultas apagadas (lo predeterminado) responde solo el bot de ingreso, y también respeta D1: sin medio
    /// de pago, responde dentro del cupo gratis del mes y pasado el cupo no encola nada.
    /// </summary>
    [Fact]
    public async Task With_consultations_off_and_without_payment_the_sign_in_bot_stops_past_the_free_quota()
    {
        var phoneNumberId = WhatsAppAttentionJourney.NewNumberId();
        await using var host = WhatsAppAttentionJourney.Host(factory, new FakeGraph(), settings: new Dictionary<string, string>
        {
            ["WhatsApp:PhoneNumberId"] = phoneNumberId,
            ["WhatsApp:AccessToken"] = "configured-token",
        });
        using var operatorClient = WhatsAppAttentionJourney.Client(host);
        var account = await AccountJourney.RegisterAsync(host, operatorClient, Ct);
        await PlatformOperators.GrantAsync(host.Services, account.UserId, [PlatformPermissions.WhatsApp.Manage], Ct);
        await AccountJourney.AuthorizeAsync(operatorClient, "platform", Ct);

        using var anonymous = WhatsAppAttentionJourney.Client(host);
        using (var paymentFailed = await WhatsAppAttentionJourney.WebhookAsync(anonymous, WhatsAppAttentionJourney.Statuses(phoneNumberId,
            WhatsAppAttentionJourney.Status("wamid.pay." + Guid.NewGuid().ToString("N"), "failed", error: 131042)), Ct))
            Assert.Equal(HttpStatusCode.OK, paymentFailed.StatusCode);
        var platformNumber = await WhatsAppAttentionJourney.JsonAsync(await operatorClient.GetAsync("/api/platform/whatsapp/number", Ct), Ct);
        Assert.False(platformNumber.GetProperty("consultationsEnabled").GetBoolean());
        var number = platformNumber.GetProperty("number");
        Assert.Equal("PaymentMissing", number.GetProperty("status").GetString());

        // Sin medio de pago, dentro del cupo gratis el bot de ingreso responde.
        var withinQuota = WhatsAppAttentionJourney.NewPhone();
        await InboundAsync(host, anonymous, phoneNumberId, withinQuota, new { type = "text", text = new { body = "Hola" } });
        Assert.NotEmpty(await OutboxAsync(host, withinQuota));

        // Pasado el cupo gratis del mes, no encola nada.
        await WhatsAppAttentionJourney.SpendFreeServiceQuotaAsync(host.Services, number.GetProperty("id").GetGuid(), Ct);
        var pastQuota = WhatsAppAttentionJourney.NewPhone();
        await InboundAsync(host, anonymous, phoneNumberId, pastQuota, new { type = "text", text = new { body = "Hola" } });
        Assert.Empty(await OutboxAsync(host, pastQuota));
    }

    private static async Task InboundAsync(WebApplicationFactory<Program> host, HttpClient client, string phoneNumberId, string from, object content)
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
        await host.Services.GetServices<IHostedService>().OfType<WhatsAppInboundProcessor>().Single().ProcessPendingAsync(Ct);
    }

    /// <summary>Lo que quedó en la cola para ese número, descifrado; lo que cifró otro host no es de esta prueba.</summary>
    private static async Task<IReadOnlyList<WhatsAppOutboundMessage>> OutboxAsync(WebApplicationFactory<Program> host, string to)
    {
        await using var scope = host.Services.CreateAsyncScope();
        var protector = scope.ServiceProvider.GetRequiredService<IPayloadProtector>();
        var rows = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().OutboxMessages.AsNoTracking()
            .Where(value => value.Channel == "whatsapp" && value.EncryptedPayload != string.Empty).ToArrayAsync(Ct);
        var list = new List<WhatsAppOutboundMessage>();
        foreach (var row in rows)
        {
            try
            {
                if (JsonSerializer.Deserialize<WhatsAppOutboundMessage>(protector.Unprotect(row.EncryptedPayload)) is { } parsed && parsed.To == to)
                    list.Add(parsed);
            }
            catch (System.Security.Cryptography.CryptographicException) { }
        }
        return list;
    }
}

using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>
/// KAN-99 y KAN-187: caption multimedia cifrado y visible en la conversación, reacciones ignoradas sin reabrir ni disparar bot,
/// lock de clientes adquirido solo al crear un contacto nuevo, y tope mensual de 1.000 mensajes de servicio gratis sin medio de
/// pago aplicado tanto al bot de la Organización como al de Plataforma.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class WhatsAppInboundTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Media_caption_is_saved_and_shown_while_emoji_reactions_neither_open_nor_reactivate_conversations()
    {
        await using var host = WhatsAppAttentionJourney.Host(factory, new FakeGraph());
        using var owner = WhatsAppAttentionJourney.Client(host);
        var (_, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        var numberId = WhatsAppAttentionJourney.NewNumberId();
        using (var connected = await WhatsAppAttentionJourney.ConnectAsync(owner, numberId, Ct))
            Assert.Equal(HttpStatusCode.Created, connected.StatusCode);

        using var anonymous = WhatsAppAttentionJourney.Client(host);
        var customer = WhatsAppAttentionJourney.NewPhone();
        // Con el reloj del host: una fecha fija deja la ventana de 24 h cerrada al día siguiente y la respuesta da 409.
        var at = host.Services.GetRequiredService<TimeProvider>().GetUtcNow().AddMinutes(-1);

        // 1) Una reacción suelta no abre conversación ni dispara bienvenida del bot.
        await SendWebhookAsync(host, anonymous, numberId, new
        {
            from = customer.TrimStart('+'),
            id = "wamid.react.initial." + Guid.NewGuid().ToString("N"),
            type = "reaction",
            timestamp = at.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture),
            reaction = new { message_id = "wamid.prev", emoji = "👍" },
        });
        var emptyList = await WhatsAppAttentionJourney.JsonAsync(
            await owner.GetAsync($"/api/organization/whatsapp/customers/conversations?search={Uri.EscapeDataString(customer)}", Ct), Ct);
        Assert.Equal(0, emptyList.GetProperty("conversations").GetProperty("totalCount").GetInt32());

        // 2) Una foto con caption conserva tanto el indicador de foto como el texto cifrado y la vista previa.
        await SendWebhookAsync(host, anonymous, numberId, new
        {
            from = customer.TrimStart('+'),
            id = "wamid.img.caption." + Guid.NewGuid().ToString("N"),
            type = "image",
            timestamp = at.AddSeconds(5).ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture),
            image = new { id = "media-receipt-1", caption = "  Este es el comprobante  " },
        });

        var list = await WhatsAppAttentionJourney.JsonAsync(
            await owner.GetAsync($"/api/organization/whatsapp/customers/conversations?search={Uri.EscapeDataString(customer)}", Ct), Ct);
        var row = Assert.Single(list.GetProperty("conversations").GetProperty("items").EnumerateArray());
        var chatId = row.GetProperty("id").GetGuid();

        var detail = await WhatsAppAttentionJourney.JsonAsync(
            await owner.GetAsync($"/api/organization/whatsapp/customers/conversations/{chatId}", Ct), Ct);
        var inboundMedia = Assert.Single(detail.GetProperty("messages").GetProperty("items").EnumerateArray(),
            item => item.GetProperty("direction").GetString() == "Inbound");
        Assert.Equal("Media", inboundMedia.GetProperty("kind").GetString());
        Assert.Equal("Image", inboundMedia.GetProperty("mediaKind").GetString());
        Assert.Equal("Este es el comprobante", inboundMedia.GetProperty("text").GetString());

        // Tomamos y respondemos para dejar el chat sin pendiente, y mandamos otra reacción: no debe reabrir ni pisar la vista previa.
        using (var replied = await WhatsAppAttentionJourney.PostAsync(owner,
            $"/api/organization/whatsapp/customers/conversations/{chatId}/messages", new { text = "Recibido, gracias." }, Ct))
            Assert.Equal(HttpStatusCode.Created, replied.StatusCode);

        await SendWebhookAsync(host, anonymous, numberId, new
        {
            from = customer.TrimStart('+'),
            id = "wamid.react.after." + Guid.NewGuid().ToString("N"),
            type = "reaction",
            timestamp = at.AddSeconds(20).ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture),
            reaction = new { message_id = "wamid.out", emoji = "🙏" },
        });

        var afterReaction = await WhatsAppAttentionJourney.JsonAsync(
            await owner.GetAsync($"/api/organization/whatsapp/customers/conversations/{chatId}", Ct), Ct);
        Assert.False(afterReaction.GetProperty("conversation").GetProperty("unread").GetBoolean());
        Assert.Equal("Recibido, gracias.", afterReaction.GetProperty("conversation").GetProperty("lastMessagePreview").GetString());
        Assert.DoesNotContain(afterReaction.GetProperty("messages").GetProperty("items").EnumerateArray(),
            item => item.GetProperty("mediaKind").ValueKind == JsonValueKind.String && item.GetProperty("mediaKind").GetString() == "Other");
        _ = tenantId;
    }

    [Fact]
    public async Task Existing_customer_skips_organization_lock_and_organization_and_platform_bots_respect_monthly_free_quota()
    {
        var lockCounter = new CustomerLockCounter();
        var platformPhoneId = WhatsAppAttentionJourney.NewNumberId();
        var graph = new FakeGraph { HasPayment = false };

        await using var host = WhatsAppAttentionJourney.Host(factory, graph, settings: new Dictionary<string, string>
        {
            ["WhatsApp:PhoneNumberId"] = platformPhoneId,
            ["WhatsApp:AccessToken"] = "platform-token-fixture",
        }).WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IWhatsAppCustomerRepository>();
            services.AddScoped<IWhatsAppCustomerRepository>(provider =>
                new CountingCustomerRepository(
                    new WhatsAppCustomerRepository(provider.GetRequiredService<ApplicationDbContext>(), provider.GetRequiredService<ITenantContext>()),
                    lockCounter));
        }));

        using var owner = WhatsAppAttentionJourney.Client(host);
        await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        var orgNumberId = WhatsAppAttentionJourney.NewNumberId();
        using var connected = await WhatsAppAttentionJourney.ConnectAsync(owner, orgNumberId, Ct);
        Assert.Equal(HttpStatusCode.Created, connected.StatusCode);
        var orgChannelId = (await WhatsAppAttentionJourney.JsonAsync(connected, Ct)).GetProperty("id").GetGuid();

        using var anonymous = WhatsAppAttentionJourney.Client(host);
        var firstCustomer = WhatsAppAttentionJourney.NewPhone();

        // 1.ª entrada del contacto nuevo: toma el lock una vez para crearlo, y sin medio de pago pero con 0 usados el bot responde.
        await WhatsAppAttentionJourney.ReceiveAsync(host, anonymous, orgNumberId, firstCustomer, "Hola 1", Ct);
        Assert.Equal(1, lockCounter.Count);
        Assert.Single(await OutboxForAsync(host, firstCustomer));

        // 2.ª entrada del mismo contacto existente: NO vuelve a tomar el lock global de clientes de la organización.
        await WhatsAppAttentionJourney.ReceiveAsync(host, anonymous, orgNumberId, firstCustomer, "Hola 2", Ct);
        Assert.Equal(1, lockCounter.Count);

        // Agotado el cupo mensual de 1.000 mensajes de servicio gratis en un canal sin medio de pago, el bot de la organización no responde.
        await WhatsAppAttentionJourney.SpendFreeServiceQuotaAsync(host.Services, orgChannelId, Ct);
        var secondCustomer = WhatsAppAttentionJourney.NewPhone();
        await WhatsAppAttentionJourney.ReceiveAsync(host, anonymous, orgNumberId, secondCustomer, "Hola sin cupo", Ct);
        Assert.Empty(await OutboxForAsync(host, secondCustomer));

        // Lo mismo para el bot de consultas de Plataforma cuando su número está sin medio de pago y alcanzó los 1.000 del mes.
        using var operatorClient = WhatsAppAttentionJourney.Client(host);
        var op = await AccountJourney.RegisterAsync(host, operatorClient, Ct);
        await PlatformOperators.GrantAsync(host.Services, op.UserId, [PlatformPermissions.WhatsApp.Manage, PlatformPermissions.WhatsApp.Attend], Ct);
        await AccountJourney.AuthorizeAsync(operatorClient, "platform", Ct);

        var platformNumber = (await WhatsAppAttentionJourney.JsonAsync(await operatorClient.GetAsync("/api/platform/whatsapp/number", Ct), Ct)).GetProperty("number");
        var platformChannelId = platformNumber.GetProperty("id").GetGuid();
        using (var enabled = await operatorClient.PutAsJsonAsync("/api/platform/whatsapp/number",
            new { consultationsEnabled = true, version = platformNumber.GetProperty("version").GetUInt32() }, Ct))
            Assert.Equal(HttpStatusCode.OK, enabled.StatusCode);

        using (var paymentFailed = await WhatsAppAttentionJourney.WebhookAsync(anonymous,
            WhatsAppAttentionJourney.Statuses(platformPhoneId,
                WhatsAppAttentionJourney.Status("wamid.pay." + Guid.NewGuid().ToString("N"), "failed", error: 131042)), Ct))
            Assert.Equal(HttpStatusCode.OK, paymentFailed.StatusCode);
        await WhatsAppAttentionJourney.SpendFreeServiceQuotaAsync(host.Services, platformChannelId, Ct);
        await host.Services.GetRequiredService<IWhatsAppChannelCache>().RefreshAsync(Ct);

        var platformVisitor = WhatsAppAttentionJourney.NewPhone();
        await WhatsAppAttentionJourney.ReceiveAsync(host, anonymous, platformPhoneId, platformVisitor, "Consulta plataforma", Ct);
        Assert.Empty(await OutboxForAsync(host, platformVisitor));
    }

    private static async Task SendWebhookAsync(WebApplicationFactory<Program> host, HttpClient anonymous, string phoneNumberId, object message)
    {
        var body = JsonSerializer.Serialize(new
        {
            @object = "whatsapp_business_account",
            entry = new[]
            {
                new
                {
                    id = "waba-" + phoneNumberId,
                    changes = new[]
                    {
                        new
                        {
                            field = "messages",
                            value = new
                            {
                                messaging_product = "whatsapp",
                                metadata = new { display_phone_number = "5491100000000", phone_number_id = phoneNumberId },
                                messages = new[] { message },
                            },
                        },
                    },
                },
            },
        });
        using var received = await WhatsAppAttentionJourney.WebhookAsync(anonymous, body, Ct);
        Assert.Equal(HttpStatusCode.OK, received.StatusCode);
        await WhatsAppAttentionJourney.ProcessInboundAsync(host, Ct);
    }

    private static async Task<IReadOnlyList<WhatsAppOutboundMessage>> OutboxForAsync(WebApplicationFactory<Program> host, string destination)
    {
        await using var scope = host.Services.CreateAsyncScope();
        var protector = scope.ServiceProvider.GetRequiredService<IPayloadProtector>();
        var rows = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().OutboxMessages.AsNoTracking()
            .Where(value => value.Channel == "whatsapp" && value.EncryptedPayload != string.Empty)
            .ToArrayAsync(Ct);
        var list = new List<WhatsAppOutboundMessage>();
        foreach (var row in rows)
        {
            try
            {
                var parsed = JsonSerializer.Deserialize<WhatsAppOutboundMessage>(protector.Unprotect(row.EncryptedPayload));
                if (parsed?.To == destination) list.Add(parsed);
            }
            catch (System.Security.Cryptography.CryptographicException) { }
        }
        return list;
    }

    private sealed class CustomerLockCounter
    {
        private int _count;
        public int Count => _count;
        public void Increment() => Interlocked.Increment(ref _count);
    }

    private sealed class CountingCustomerRepository(IWhatsAppCustomerRepository inner, CustomerLockCounter counter) : IWhatsAppCustomerRepository
    {
        public Task LockAsync(CancellationToken ct)
        {
            counter.Increment();
            return inner.LockAsync(ct);
        }

        public Task<WhatsAppCustomer?> GetByWaIdForUpdateAsync(string waId, CancellationToken ct) => inner.GetByWaIdForUpdateAsync(waId, ct);
        public Task<IReadOnlyList<WhatsAppCustomer>> ListByWaIdsForUpdateAsync(IReadOnlyCollection<string> waIds, CancellationToken ct) =>
            inner.ListByWaIdsForUpdateAsync(waIds, ct);
        public Task<WhatsAppCustomer?> GetAsync(Guid id, uint? expectedVersion, CancellationToken ct) => inner.GetAsync(id, expectedVersion, ct);
        public void Add(WhatsAppCustomer customer) => inner.Add(customer);
    }
}

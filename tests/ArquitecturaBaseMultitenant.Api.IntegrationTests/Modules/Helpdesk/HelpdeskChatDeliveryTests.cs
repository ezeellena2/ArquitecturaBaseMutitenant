using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;

/// <summary>D3 y H7. El número de Plataforma y el drenaje por canal requieren una base de prueba exclusiva.</summary>
public sealed partial class HelpdeskChatDeliveryTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Platform = "/api/platform/whatsapp";
    private const string Secret = "No puedo actualizar mi domicilio de prueba";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Two_replicas_recover_one_private_order_without_exposing_the_description_or_the_photo()
    {
        var phone = WhatsAppAttentionJourney.NewPhone();
        var probe = new Probe(WhatsAppAttentionJourney.NewNumberId(), phone);
        var ring = new EphemeralDataProtectionProvider();
        await using var configured = WhatsAppAttentionJourney.Host(factory, new FakeGraph(), settings: new Dictionary<string, string>
        {
            ["WhatsApp:PhoneNumberId"] = probe.NumberId,
            ["WhatsApp:AccessToken"] = "synthetic-token",
            ["Authentication:LoginCode:HashKey"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
        });
        await using var first = configured.WithWebHostBuilder(builder =>
        {
            HelpdeskTestHost.Configure(builder, syncWorker: false);
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton<IDataProtectionProvider>(ring);
                probe.Install(services);
            });
        });
        await using var other = first.WithWebHostBuilder(_ => { });
        using var manager = await PlatformWhatsAppBotTests.OperatorAsync(first);
        var start = await ConfigureMenuAsync(manager);
        using var owner = WhatsAppAttentionJourney.Client(first);
        using var outsider = WhatsAppAttentionJourney.Client(other);
        var author = await AccountJourney.RegisterAsync(first, owner, Ct);
        var tenant = await HelpdeskRequestPersistenceTests.EnableAsync(first, owner, author, "Norte");
        await HelpdeskRequestPersistenceTests.EnableAsync(other, outsider, await AccountJourney.RegisterAsync(other, outsider, Ct), "Sur");
        await VerifyAsync(first, author.UserId, phone);

        // La elección es la primera entrada del chat. El número y el permiso se resuelven antes de guardar la conversación.
        var type = await StepAsync(Choice(start));
        Assert.Contains("Norte", type.Body);
        Assert.DoesNotContain("Sur", type.Body);
        var description = await StepAsync(Choice(Select(type, "Un problema")));
        Assert.Contains("pasó", description.Body);
        var privacy = await StepAsync(new { type = "text", text = new { body = Secret } });
        await StepAsync(Choice(Select(privacy, "Privado")));
        var photos = await StepAsync(probe.Image);
        var review = await StepAsync(Choice(Select(photos, "Revisar pedido")));
        Assert.Contains(Secret, review.Body);
        Assert.Equal(0, probe.Downloads);
        await using (var before = HelpdeskPermissionChange.Open(first.Services, tenant))
            Assert.False(await before.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<HelpdeskRequest>().AnyAsync(Ct));

        var confirm = Choice(Select(review, "Enviar"));
        await Task.WhenAll(ReceiveAsync(first, confirm), ReceiveAsync(other, confirm));
        var key = await CommitWithoutSendingAsync(first.Services, other.Services, tenant, probe);
        Assert.Equal(1, probe.Downloads);
        await DrainOneAsync(other.Services);
        Assert.Contains("Recibimos", probe.Next().Body);
        Assert.Equal(1, probe.Downloads);
        await ReceiveAsync(first, confirm);
        Assert.Equal(0, await DrainAsync(first.Services));
        probe.AssertEmpty();

        await CheckOrderAsync(first.Services, tenant, author.UserId, owner, outsider);
        using var attendant = await PlatformWhatsAppBotTests.OperatorAsync(first, PlatformPermissions.WhatsApp.Attend);
        await CheckPrivacyAsync(first.Services, key, attendant);
        await CheckExpirationAsync(other.Services, key);

        async Task<WhatsAppOutboundMessage> StepAsync(object content)
        {
            await ReceiveAsync(first, content);
            await DrainOneAsync(other.Services);
            return probe.Next();
        }

        async Task ReceiveAsync(WebApplicationFactory<Program> host, object content)
        {
            using var anonymous = WhatsAppAttentionJourney.Client(host);
            await PlatformWhatsAppBotTests.InboundAsync(host, anonymous, probe.NumberId, phone, content);
        }
    }

    private static async Task<WhatsAppReplyButton> ConfigureMenuAsync(HttpClient manager)
    {
        var number = (await WhatsAppAttentionJourney.JsonAsync(await manager.GetAsync(Platform + "/number", Ct), Ct)).GetProperty("number");
        using var enabled = await manager.PutAsJsonAsync(Platform + "/number",
            new { consultationsEnabled = true, version = number.GetProperty("version").GetUInt32() }, Ct);
        Assert.Equal(HttpStatusCode.OK, enabled.StatusCode);
        using var saved = await manager.PutAsJsonAsync(Platform + "/bot",
            PlatformWhatsAppBotTests.Bot([new { label = "Ayuda", action = "Support" }], 0), Ct);
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        var result = await WhatsAppAttentionJourney.JsonAsync(saved, Ct);
        Assert.True(result.GetProperty("supportAvailable").GetBoolean());
        var menu = result.GetProperty("menu");
        Assert.Equal(PlatformWhatsAppBot.SignInOptionId, menu[0].GetProperty("id").GetGuid());
        return new(BotButtons.Option(menu[1].GetProperty("id").GetGuid()), "Ayuda");
    }

    private static async Task VerifyAsync(WebApplicationFactory<Program> host, Guid userId, string phone)
    {
        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var method = LoginMethod.CreatePhone(userId, PhoneNumber.Create(phone).Value);
        Assert.True(method.Verify(services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime.AddMinutes(-1)).IsSuccess);
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            services.GetRequiredService<ILoginMethodRepository>().Add(method);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess);
    }

    private static WhatsAppReplyButton Select(WhatsAppOutboundMessage prompt, string label) =>
        Assert.Single(prompt.ListRows!, row => row.Title == label);

    private static object Choice(WhatsAppReplyButton row) => new
    {
        id = "wamid.guide." + Guid.NewGuid().ToString("N"),
        type = "interactive",
        interactive = new { type = "list_reply", list_reply = new { id = row.Id, title = row.Title } },
    };

    private static async Task CheckOrderAsync(IServiceProvider root, Guid tenant, Guid user, HttpClient owner, HttpClient outsider)
    {
        await using var scope = HelpdeskPermissionChange.Open(root, tenant);
        var services = scope.ServiceProvider;
        var db = services.GetRequiredService<ApplicationDbContext>();
        var row = Assert.Single(await db.Set<HelpdeskRequest>().AsNoTracking().ToListAsync(Ct));
        Assert.Equal(tenant, row.TenantId);
        Assert.Equal(user, row.AuthorId);
        Assert.Equal((await services.GetRequiredService<IMemberReader>().FindByUserIdAsync(user, Ct))!.PeriodId, row.AuthorPeriodId);
        Assert.Equal(HelpdeskRequestOrigin.WhatsApp, row.Origin);
        Assert.Equal(HelpdeskVisibility.Private, row.Visibility);
        Assert.Equal(Secret, row.Description);
        var path = $"/api/organization/helpdesk/requests/{row.Id}";
        using var own = await owner.GetAsync(path, Ct);
        Assert.Equal(HttpStatusCode.OK, own.StatusCode);
        Assert.Single((await WhatsAppAttentionJourney.JsonAsync(own, Ct)).GetProperty("captures").EnumerateArray());
        using var foreign = await outsider.GetAsync(path, Ct);
        Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
        Assert.DoesNotContain(Secret, await foreign.Content.ReadAsStringAsync(Ct));
    }

    private static async Task CheckExpirationAsync(IServiceProvider root, ServiceRequestReplyKey key)
    {
        await using var scope = root.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var steps = db.Set<HelpdeskChatEntry>().AsNoTracking().Where(step => step.ChatId == key.ChatId);
        var final = await steps.SingleAsync(step => step.Id == key.MessageId, Ct);
        Assert.NotNull(final.CompletedDraftId);
        Assert.DoesNotContain(Secret, final.ProtectedDraft ?? string.Empty);
        Assert.DoesNotContain(Probe.Photo, final.ProtectedDraft ?? string.Empty);
        var cleanup = scope.ServiceProvider.GetRequiredService<IHelpdeskRetentionBatchService>();
        Assert.True((await cleanup.DeleteChatStepsAsync(final.ExpiresAtUtc.AddTicks(-10), 32, Ct)).IsSuccess);
        Assert.True(await steps.AnyAsync(step => step.Id == key.MessageId, Ct));
        var removed = await cleanup.DeleteChatStepsAsync(final.ExpiresAtUtc, 32, Ct);
        Assert.True(removed.IsSuccess);
        Assert.True(removed.Value > 0);
        Assert.False(await steps.AnyAsync(step => step.Id == key.MessageId, Ct));
        Assert.Equal(0, (await cleanup.DeleteChatStepsAsync(final.ExpiresAtUtc, 32, Ct)).Value);
    }

    private static async Task CheckPrivacyAsync(IServiceProvider root, ServiceRequestReplyKey key, HttpClient attendant)
    {
        await using var scope = root.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var chat = await db.Set<PlatformWhatsAppChat>().AsNoTracking().SingleAsync(row => row.Id == key.ChatId, Ct);
        Assert.Equal("Pedido de soporte", chat.LastMessagePreview);
        var messages = await db.Set<PlatformWhatsAppChatMessage>().AsNoTracking().Where(m => m.ChatId == key.ChatId).ToListAsync(Ct);
        Assert.Equal(7, messages.Count);
        Assert.All(messages, message =>
        {
            Assert.Equal("Pedido de soporte", message.Text);
            Assert.Null(message.MediaKind);
        });
        using var view = await attendant.GetAsync($"{Platform}/conversations/{key.ChatId}", Ct);
        Assert.Equal(HttpStatusCode.OK, view.StatusCode);
        var body = await view.Content.ReadAsStringAsync(Ct);
        Assert.Contains("Pedido de soporte", body);
        Assert.DoesNotContain(Secret, body);
        Assert.DoesNotContain(Probe.Photo, body);
    }
}

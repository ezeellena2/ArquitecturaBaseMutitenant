using System.Net;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

public sealed partial class WhatsAppFlowRepliesTests
{
    [Fact]
    public async Task A_timely_catalog_reply_survives_cleanup_while_disabled_and_registers_once_after_reactivation()
    {
        var clock = new AdvancingTimeProvider(TimeProvider.System.GetUtcNow());
        var cloud = new CapturingCloudHandler();
        var media = new OwnershipMedia();
        await using var host = CreateHost(factory, new FakeGraph(), new PublishingFakeFlowClient(), cloud: cloud, clock: clock)
            .WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IWhatsAppMediaClient>();
                services.AddSingleton<IWhatsAppMediaClient>(media);
            }));
        using var anonymous = TestClockCookies.Client(host, new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        using var client = TestClockCookies.Client(host, new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var (_, tenant) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, client, Ct);
        await FormsTestData.EnableAsync(factory, tenant);
        clock.SyncToAtLeast(TimeProvider.System.GetUtcNow().AddSeconds(2));
        var number = WhatsAppAttentionJourney.NewNumberId();
        using var connected = await WhatsAppAttentionJourney.ConnectAsync(client, number, Ct);
        Assert.Equal(HttpStatusCode.Created, connected.StatusCode);
        var catalog = await FormsTestData.CreateManualAsync(factory, tenant, "Insumos", ("I-01", "Semillas"));
        var (form, version, fields) = await CreateAndPublishRichFormAsync(client, host.Services, tenant, catalog.Id, photo: true);
        var phone = WhatsAppAttentionJourney.NewPhone();
        await ReceiveTextAndDrainAsync(host, anonymous, number, phone, "Hola", clock.GetUtcNow());
        var chat = await FindChatIdAsync(client, CustomersInbox, phone);
        var (id, token) = await SendFormAndExtractTokenAsync(client, host.Services, cloud, CustomersInbox, chat, form, version);
        var sent = await ReadSessionAsync(host.Services, tenant, id);
        Assert.NotNull(sent.ProtectedOffer);
        var payload = JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["flow_token"] = token,
            [fields.Single(f => f.Type == StructuredQuestionType.ShortText).Key] = "Compra",
            [fields.Single(f => f.Type == StructuredQuestionType.Number).Key] = "1",
            [fields.Single(f => f.Type == StructuredQuestionType.Choice).Key] = "o1",
            [fields.Single(f => f.Type == StructuredQuestionType.Photo).Key] =
                new[] { new { id = 11, file_name = "foto.png", mime_type = "image/png", sha256 = media.Hash } },
        });
        var wamid = "wamid.paused." + Guid.NewGuid().ToString("N");
        await PostNfmReplyOnlyAsync(anonymous, number, phone, wamid, payload, clock.GetUtcNow());
        await WhatsAppAttentionJourney.DisableAsync(host, tenant, Ct);
        await WhatsAppAttentionJourney.ProcessInboundAsync(host, Ct);
        var message = await ReadWhatsAppMessageAsync(host.Services, wamid);
        Assert.True(message.NextAttemptAtUtc > clock.GetUtcNow().UtcDateTime);
        clock.SyncToAtLeast(new DateTimeOffset(sent.ExpiresAtUtc.AddHours(25)));
        var cleanup = WhatsAppFlowSessionRetentionTests.CreateCleanupJob(host.Services);
        await cleanup.RunOnceAsync(Ct);
        var waiting = await ReadSessionAsync(host.Services, tenant, id);
        Assert.Null(waiting.ResponseMessageId);
        Assert.Equal(sent.ProtectedOffer, waiting.ProtectedOffer);

        media.BeforeContent = async () =>
        {
            await cleanup.RunOnceAsync(Ct);
            var receiving = await ReadSessionAsync(host.Services, tenant, id);
            Assert.Equal(WhatsAppFlowSessionState.Receiving, receiving.State);
            Assert.Equal(sent.ProtectedOffer, receiving.ProtectedOffer);
        };
        await WhatsAppAttentionJourney.SetEnabledAsync(host, tenant, WhatsAppFeature.Key, true, Ct);
        await WhatsAppAttentionJourney.ProcessInboundAsync(host, Ct);
        var completed = await ReadSessionAsync(host.Services, tenant, id);
        Assert.Equal(WhatsAppFlowSessionState.Completed, completed.State);
        Assert.NotNull(completed.RecordId);
        Assert.Null(completed.ProtectedOffer);
        await cleanup.RunOnceAsync(Ct);
        await WhatsAppAttentionJourney.ProcessInboundAsync(host, Ct);
        Assert.Equal(completed.RecordId, (await ReadSessionAsync(host.Services, tenant, id)).RecordId);
        Assert.Equal(1, media.Downloads);
        await using var scope = host.Services.CreateAsyncScope();
        using var entered = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenant);
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var record = await db.Set<FormRecord>().SingleAsync(r => r.DefinitionId == form, Ct);
        Assert.Equal(completed.RecordId, record.Id);
        Assert.Equal(1, await db.Set<FormRecordFile>().CountAsync(f => f.RecordId == record.Id, Ct));
    }
}

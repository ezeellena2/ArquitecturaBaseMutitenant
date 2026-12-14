using System.Net;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;
using ArquitecturaBaseMultitenant.Application.Configuration.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Messaging;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Seed;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Messaging;

public sealed partial class OutboxExpirationTests
{
    [Fact]
    public async Task WhatsApp_observer_consolidates_expired_platform_and_organization_chats_and_broadcasts_without_marking_payment_missing()
    {
        await factory.Services.SeedDatabaseAsync(Ct);
        await PlatformWhatsAppNumberReset.DisconnectAsync(factory, Ct);
        var clock = new FakeTimeProvider(TimeProvider.System.GetUtcNow().AddMinutes(1));
        var graph = new FakeGraph();
        using var meta = new OkMetaHandler();

        await using var host = WhatsAppAttentionJourney.Host(factory, graph).WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<TimeProvider>();
                services.AddSingleton<TimeProvider>(clock);
                services.AddHttpClient<WhatsAppCloudClient>().ConfigurePrimaryHttpMessageHandler(() => meta);
            }));
        using var ownerClient = WhatsAppAttentionJourney.Client(host);
        var (owner, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, ownerClient, Ct);
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var orgNumberId = WhatsAppAttentionJourney.NewNumberId();
        var platNumberId = "plat-" + WhatsAppAttentionJourney.NewNumberId();

        using var orgConnected = await WhatsAppAttentionJourney.ConnectAsync(ownerClient, orgNumberId, Ct);
        Assert.Equal(HttpStatusCode.Created, orgConnected.StatusCode);
        var orgChannelId = (await WhatsAppAttentionJourney.JsonAsync(orgConnected, Ct)).GetProperty("id").GetGuid();

        var platChannel = WhatsAppChannel.Connect(null, null, platNumberId, "waba-" + platNumberId,
            PhoneNumber.Create("+5491130000111").Value, "Plat Expiration", false, true, WhatsAppChannelSource.Configuration,
            WhatsAppChannel.PlatformUsageTimeZoneId, nowUtc);

        Guid platChatMessageId = Guid.Empty;
        Guid orgChatMessageId = Guid.Empty;
        Guid recipientId = Guid.Empty;
        Guid validOutboxId = Guid.Empty;

        await using (var scope = host.Services.CreateAsyncScope())
        {
            var outbox = scope.ServiceProvider.GetRequiredService<IOutbox>();
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
            {
                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var events = scope.ServiceProvider.GetRequiredService<ISecurityEventRepository>();
                events.Add(SecurityEvent.ForPlatformSettings(AuditActorKind.System, Guid.Empty, "Test platform channel", nowUtc));

                var platOutbound = new WhatsAppOutboundMessage(platNumberId, "+5491150000201", "", "es", [], Body: "Respuesta plat");
                var platOutboxId = outbox.Enqueue(
                    "whatsapp",
                    JsonSerializer.Serialize(platOutbound),
                    options: new OutboxEnqueueOptions(
                        Destination: "+5491150000201",
                        Priority: OutboxPriority.Reply,
                        DiscardAfterUtc: nowUtc.AddMinutes(5)));

                var platChat = PlatformWhatsAppChat.Create(platChannel.Id, PhoneNumber.Create("+5491150000201").Value, nowUtc);
                var platChatMsg = PlatformWhatsAppChatMessage.Outbound(
                    platChat.Id, WhatsAppChatMessageKind.Text, owner.UserId, "Operador", "Respuesta plat", platOutboxId, null, nowUtc);
                platChatMessageId = platChatMsg.Id;

                var validOutbound = new WhatsAppOutboundMessage(
                    orgNumberId, "+5491150000299", "codigo_ingreso", "es", ["123456"], "123456", true, ChannelId: orgChannelId);
                validOutboxId = outbox.Enqueue(
                    "whatsapp",
                    JsonSerializer.Serialize(validOutbound),
                    options: new OutboxEnqueueOptions(
                        Destination: "+5491150000299",
                        Priority: OutboxPriority.Notice,
                        DiscardAfterUtc: nowUtc.AddMinutes(30)));

                db.AddRange(platChannel, platChat, platChatMsg);
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, Ct);
        }

        await using (var scope = host.Services.CreateAsyncScope())
        {
            using var tenantScope = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
            var outbox = scope.ServiceProvider.GetRequiredService<IOutbox>();
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
            {
                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var customer = WhatsAppCustomer.Create(PhoneNumber.Create("+5491150000202").Value, nowUtc);
                var orgChat = WhatsAppChat.ForCustomer(orgChannelId, PhoneNumber.Create("+5491150000202").Value, customer.Id, nowUtc);

                var orgOutbound = new WhatsAppOutboundMessage(
                    orgNumberId, "+5491150000202", "", "es", [], Body: "Respuesta org", ChannelId: orgChannelId);
                var orgOutboxId = outbox.Enqueue(
                    "whatsapp",
                    JsonSerializer.Serialize(orgOutbound),
                    options: new OutboxEnqueueOptions(
                        Destination: "+5491150000202",
                        Priority: OutboxPriority.Reply,
                        DiscardAfterUtc: nowUtc.AddMinutes(5)));
                var orgChatMsg = WhatsAppChatMessage.Outbound(
                    orgChat.Id, WhatsAppChatMessageKind.Text, owner.UserId, "Dueña", "Respuesta org", orgOutboxId, null, nowUtc);
                orgChatMessageId = orgChatMsg.Id;

                var broadcastOutbound = new WhatsAppOutboundMessage(
                    orgNumberId, "+5491150000203", "promo_test", "es", [], ChannelId: orgChannelId, BroadcastOrganizationId: tenantId);
                var broadcastOutboxId = outbox.Enqueue(
                    "whatsapp",
                    JsonSerializer.Serialize(broadcastOutbound),
                    options: new OutboxEnqueueOptions(
                        Destination: "+5491150000203",
                        Priority: OutboxPriority.Notice,
                        DiscardAfterUtc: nowUtc.AddMinutes(5)));
                var broadcast = WhatsAppBroadcast.Create(
                    "Difusión vencida", Guid.NewGuid(), "Promo", [], WhatsAppAudienceKind.AllAccepting, null, null, 1,
                    new Money(0.1m, CurrencyCode.Create("USD").Value));
                var recipient = WhatsAppBroadcastRecipient.Create(
                    broadcast.Id, customer.Id, PhoneNumber.Create("+5491150000203").Value, nowUtc);
                recipient.MarkSent(broadcastOutboxId, nowUtc);
                recipientId = recipient.Id;

                db.AddRange(customer, orgChat, orgChatMsg, broadcast, recipient);
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, Ct);
        }

        clock.Advance(TimeSpan.FromMinutes(10));

        var drain = new OutboxDrain(
            host.Services.GetRequiredService<IServiceScopeFactory>(),
            clock,
            Options.Create(new OutboxOptions { BatchSize = 25, DrainInBackground = true }),
            []);
        await drain.DrainAsync(Ct);

        // The drain also sends what other tests of the shared host left pending: count only this test's numbers.
        Assert.Equal(1, meta.CallsTo("50000299"));
        Assert.Equal(0, meta.CallsTo("50000201") + meta.CallsTo("50000202") + meta.CallsTo("50000203"));

        await using (var verifyPlatform = host.Services.CreateAsyncScope())
        {
            var db = verifyPlatform.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var platMsg = await db.Set<PlatformWhatsAppChatMessage>().AsNoTracking()
                .SingleAsync(row => row.Id == platChatMessageId, Ct);
            Assert.Equal(WhatsAppChatMessageStatus.Failed, platMsg.Status);
            Assert.Equal(OutboxMessage.ExpiredCode, platMsg.FailureReason);

            var validOutbox = await db.OutboxMessages.AsNoTracking().SingleAsync(row => row.Id == validOutboxId, Ct);
            Assert.Equal(OutboxStatus.Sent, validOutbox.Status);

            var channels = await db.Set<WhatsAppChannel>().AsNoTracking()
                .Where(row => row.Id == orgChannelId || row.Id == platChannel.Id)
                .ToArrayAsync(Ct);
            Assert.All(channels, channel => Assert.Equal(WhatsAppNumberStatus.Connected, channel.Status));
        }

        await using (var verifyOrg = host.Services.CreateAsyncScope())
        {
            using var tenantScope = verifyOrg.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
            var orgMsg = await verifyOrg.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            {
                var db = verifyOrg.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var chatMessage = await db.Set<WhatsAppChatMessage>().AsNoTracking()
                    .SingleAsync(row => row.Id == orgChatMessageId, ct);
                var broadcastRecipient = await db.Set<WhatsAppBroadcastRecipient>().AsNoTracking()
                    .SingleAsync(row => row.Id == recipientId, ct);
                return Result.Success((chatMessage, broadcastRecipient));
            }, CommitPolicy.OnSuccess, Ct);

            Assert.Equal(WhatsAppChatMessageStatus.Failed, orgMsg.Value.chatMessage.Status);
            Assert.Equal(OutboxMessage.ExpiredCode, orgMsg.Value.chatMessage.FailureReason);
            Assert.Equal(WhatsAppRecipientStatus.Failed, orgMsg.Value.broadcastRecipient.Status);
            Assert.Equal(OutboxMessage.ExpiredCode, orgMsg.Value.broadcastRecipient.FailureReason);
        }
    }

    private sealed class OkMetaHandler : HttpMessageHandler
    {
        private readonly System.Collections.Concurrent.ConcurrentQueue<string> _bodies = new();
        private int _calls;

        public int CallsTo(string numberPart) => _bodies.Count(body => body.Contains(numberPart, StringComparison.Ordinal));

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            _bodies.Enqueue(request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken));
            var index = Interlocked.Increment(ref _calls);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent($"{{\"messages\":[{{\"id\":\"wamid.exp.valid.{index}\"}}]}}"),
            };
        }
    }
}

using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Configuration.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

public sealed class WhatsAppFlowReplyLossWebhookTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Signed_loss_is_saved_once_and_only_an_existing_recipient_schedules_a_resend()
    {
        var signals = new ConcurrentQueue<(ResendLostFlowReply Message, TimeSpan Delay)>();
        await using var baseHost = WhatsAppAttentionJourney.Host(factory, new FakeGraph());
        await using var host = baseHost.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IMessageQueue>();
            services.AddScoped<IMessageQueue>(sp => new LossQueue(sp.GetRequiredService<ApplicationDbContext>(), signals));
        }));
        using var ownerClient = WhatsAppAttentionJourney.Client(host);
        var (_, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, ownerClient, Ct);
        var number = WhatsAppAttentionJourney.NewNumberId();
        using var connected = await WhatsAppAttentionJourney.ConnectAsync(ownerClient, number, Ct);
        Assert.Equal(HttpStatusCode.Created, connected.StatusCode);
        var channelId = (await WhatsAppAttentionJourney.JsonAsync(connected, Ct)).GetProperty("id").GetGuid();

        using var webhook = WhatsAppAttentionJourney.Client(host);
        var clock = host.Services.GetRequiredService<TimeProvider>();
        var now = clock.GetUtcNow();
        var contact = WhatsAppContact.Create(PhoneNumber.Create(WhatsAppAttentionJourney.NewPhone()).Value, now.UtcDateTime);
        var unknownPhone = WhatsAppAttentionJourney.NewPhone();
        await using (var scope = host.Services.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            var db = services.GetRequiredService<ApplicationDbContext>();
            await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
            {
                db.Set<WhatsAppContact>().Add(contact);
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, Ct);
        }

        var lost = "wamid.flow-loss." + Guid.NewGuid().ToString("N");
        var unknown = lost + ".unknown";
        var foreign = lost + ".foreign";
        var timestamp = now.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
        var body = WhatsAppAttentionJourney.Statuses(number, Failure(lost, contact.WaId, timestamp), Failure(unknown, unknownPhone, timestamp));
        var foreignBody = WhatsAppAttentionJourney.Statuses(number + "-foreign", Failure(foreign, contact.WaId, timestamp));
        using var received = await WhatsAppAttentionJourney.WebhookAsync(webhook, body, Ct);
        using var repeated = await WhatsAppAttentionJourney.WebhookAsync(webhook, body, Ct);
        using var unrelated = await WhatsAppAttentionJourney.WebhookAsync(webhook, foreignBody, Ct);
        Assert.Equal(HttpStatusCode.OK, received.StatusCode);
        Assert.Equal(HttpStatusCode.OK, repeated.StatusCode);
        Assert.Equal(HttpStatusCode.OK, unrelated.StatusCode);

        await using var inspection = host.Services.CreateAsyncScope();
        var reader = inspection.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var receipts = await reader.Set<WhatsAppMessage>().AsNoTracking()
            .Where(row => row.Wamid == lost || row.Wamid == unknown || row.Wamid == foreign).ToArrayAsync(Ct);
        Assert.Equal(2, receipts.Length);
        Assert.All(receipts, receipt => Assert.Equal("failed", receipt.EventType));
        var receipt = Assert.Single(receipts, row => row.Wamid == lost);
        Assert.Equal(channelId, receipt.ChannelId);
        Assert.Equal(contact.Id, receipt.ContactId);
        Assert.Null(Assert.Single(receipts, row => row.Wamid == unknown).ContactId);
        Assert.False(await reader.Set<WhatsAppContact>().AsNoTracking().AnyAsync(row => row.WaId == unknownPhone, Ct));

        var signal = Assert.Single(signals);
        Assert.Equal(new ResendLostFlowReply(tenantId, receipt.Id), signal.Message);
        var timeouts = inspection.ServiceProvider.GetRequiredService<IOptions<OutboxOptions>>().Value;
        Assert.True(signal.Delay > timeouts.DeliveryTimeoutFor("whatsapp") + TimeSpan.FromSeconds(timeouts.CompletionTimeoutSeconds));
    }

    private static object Failure(string id, string recipient, string timestamp) => new
    {
        id,
        status = "failed",
        recipient_id = recipient.TrimStart('+'),
        timestamp,
        errors = new[] { new { code = 131052 } },
    };

    private sealed class LossQueue(ApplicationDbContext db, ConcurrentQueue<(ResendLostFlowReply Message, TimeSpan Delay)> signals) : IMessageQueue
    {
        public Task SendAsync<TMessage>(TMessage message, CancellationToken ct) where TMessage : class, IQueuedMessage =>
            SendAsync(message, TimeSpan.Zero, ct);

        public Task SendAsync<TMessage>(TMessage message, TimeSpan delay, CancellationToken ct) where TMessage : class, IQueuedMessage
        {
            if (message is ResendLostFlowReply resend)
            {
                Assert.NotNull(db.Database.CurrentTransaction);
                signals.Enqueue((resend, delay));
            }

            return Task.CompletedTask;
        }
    }
}

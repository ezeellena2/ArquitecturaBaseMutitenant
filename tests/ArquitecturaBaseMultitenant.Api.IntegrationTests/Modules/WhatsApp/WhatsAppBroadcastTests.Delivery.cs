using System.Net;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

public sealed partial class WhatsAppBroadcastTests
{
    [Theory]
    [InlineData(false, "Sent", 1)]
    [InlineData(true, "Unsubscribed", 0)]
    public async Task A_queued_recipient_requires_live_consent_and_confirmation_before_closing(
        bool revokeConsent, string outcome, int posts)
    {
        var meta = new FakeMeta();
        await using var host = MetaHost(meta);
        using var owner = WhatsAppAttentionJourney.Client(host);
        await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        using var anonymous = WhatsAppAttentionJourney.Client(host);
        var phone = WhatsAppAttentionJourney.NewPhone();
        var id = await StageDueBroadcastAsync(host, owner, anonymous, "Promo entrega", "promo_entrega", phone);
        await DispatchAsync(host);
        var queued = await DetailAsync(owner, id);
        Assert.Equal("Sending", Status(queued));
        Assert.Equal("Queued", Assert.Single(Recipients(queued)).Item2);
        if (revokeConsent) await ConsentAsync(owner, phone, "Declined", []);
        await DeliverAsync(host);
        await DeliverAsync(host);
        var settled = await DetailAsync(owner, id);
        Assert.Equal(posts, meta.Count(phone, "promo_entrega"));
        Assert.Equal(outcome, Assert.Single(Recipients(settled)).Item2);
        Assert.Equal("Sent", Status(settled));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task A_deadline_after_enqueue_prevents_the_post_and_releases_only_the_unsent_recipient(
        bool expireOutbox, bool loseNotification)
    {
        var meta = new FakeMeta();
        await using var host = MetaHost(meta);
        using var owner = WhatsAppAttentionJourney.Client(host);
        var (_, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        using var anonymous = WhatsAppAttentionJourney.Client(host);
        var phone = WhatsAppAttentionJourney.NewPhone();
        var id = await StageDueBroadcastAsync(host, owner, anonymous, "Promo limite", "promo_limite", phone);
        await DispatchAsync(host);
        Assert.Equal(1, await QueuedCountAsync(host, tenantId, id));

        // Con plazo largo en el outbox decide el último control del POST. Con plazo corto lo vence el drenaje.
        var revision = 0;
        await using (var scope = host.Services.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            using var entered = services.GetRequiredService<ITenantScope>().Enter(tenantId);
            await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            {
                var campaign = await services.GetRequiredService<IWhatsAppBroadcastRepository>().GetForUpdateAsync(id, null, ct);
                var nowUtc = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
                var db = services.GetRequiredService<ApplicationDbContext>();
                revision = campaign!.ScheduleRevision;
                db.Entry(campaign).Property(row => row.EffectiveSendUntilUtc).CurrentValue = nowUtc;
                if (expireOutbox)
                {
                    var recipient = Assert.Single(await services.GetRequiredService<IWhatsAppBroadcastRepository>()
                        .ListQueuedAsync(id, null, 2, ct));
                    var outbox = await db.OutboxMessages.SingleAsync(row => row.Id == recipient.OutboxMessageId, ct);
                    db.Entry(outbox).Property(row => row.DiscardAfterUtc).CurrentValue = nowUtc;
                    if (loseNotification) Assert.True(outbox.TryExpire(nowUtc));
                }
                services.GetRequiredService<ISecurityEventRepository>().Add(SecurityEvent.ForTenantFeatures(
                    AuditActorKind.System, Guid.Empty, tenantId, "WhatsApp broadcast deadline fixture", nowUtc));
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
        }

        await DeliverAsync(host);
        if (loseNotification)
        {
            await using var scope = host.Services.CreateAsyncScope();
            using var entered = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
            var service = scope.ServiceProvider.GetRequiredService<IWhatsAppBroadcastDispatchService>();
            Assert.True((await service.PauseNextAsync(Ct, new TriggerWhatsAppBroadcast(tenantId, id, revision, Closing: true))).IsSuccess);
        }
        await DispatchAsync(host);
        var detail = await DetailAsync(owner, id);
        Assert.Equal(0, meta.Count(phone, "promo_limite"));
        Assert.Equal("Paused", Status(detail));
        Assert.Equal("Pending", Assert.Single(Recipients(detail)).Item2);
        Assert.Equal(0, await QueuedCountAsync(host, tenantId, id));
    }

    [Fact]
    public async Task An_ambiguous_meta_response_is_never_put_back_on_the_broadcast_queue()
    {
        var meta = new MissingReceiptMeta();
        await using var host = WhatsAppAttentionJourney.Host(factory, new FakeGraph(), templates: new FakeTemplates())
            .WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
                services.AddHttpClient<WhatsAppCloudClient>().ConfigurePrimaryHttpMessageHandler(() => meta)));
        using var owner = WhatsAppAttentionJourney.Client(host);
        await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        using var anonymous = WhatsAppAttentionJourney.Client(host);
        var id = await StageDueBroadcastAsync(host, owner, anonymous, "Promo dudosa", "promo_dudosa", WhatsAppAttentionJourney.NewPhone());
        await DispatchAsync(host);
        await DeliverAsync(host);
        await DispatchAsync(host);
        await DeliverAsync(host);
        Assert.Equal(1, meta.Posts);
        Assert.Equal("Uncertain", Assert.Single(Recipients(await DetailAsync(owner, id))).Item2);
    }

    private sealed class MissingReceiptMeta : HttpMessageHandler
    {
        private int posts;
        internal int Posts => Volatile.Read(ref posts);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellationToken));
            if (body.RootElement.TryGetProperty("template", out var template) && template.GetProperty("name").GetString() == "promo_dudosa")
                Interlocked.Increment(ref posts);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{}") };
        }
    }
}

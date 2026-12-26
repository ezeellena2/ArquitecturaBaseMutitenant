using System.Net;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

public sealed partial class WhatsAppBroadcastTests
{
    [Fact]
    public async Task A_fresh_campaign_lock_reads_the_row_and_its_version_once()
    {
        var counter = new QueryCounter();
        await using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.ConfigureDbContext<ApplicationDbContext>(options => options.AddInterceptors(counter))));
        var (tenantId, _) = await WhatsAppBroadcastPacingTests.SeedBroadcastScenarioAsync(factory, true, 1, 0,
            factory.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime);
        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var entered = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var db = services.GetRequiredService<ApplicationDbContext>();
        var row = await db.Set<WhatsAppBroadcast>().AsNoTracking().SingleAsync(Ct);
        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            counter.Target = db;
            var locked = await services.GetRequiredService<IWhatsAppBroadcastRepository>().GetForUpdateAsync(row.Id, row.Version, ct);
            Assert.Equal(row.Version, locked!.Version);
            Assert.Equal(1, counter.Count);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
    }

    /// <summary>
    /// Un aviso manda varias tandas con el mismo contexto. Si otra copia devolvió a los que encoló la primera, la segunda los tiene que ver
    /// pendientes: con la instancia de antes, su mensaje quedaría en la cola sin dueño.
    /// </summary>
    [Fact]
    public async Task A_later_batch_sees_the_recipients_that_another_copy_returned()
    {
        await using var host = MetaHost(new FakeMeta());
        using var owner = WhatsAppAttentionJourney.Client(host);
        var (_, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        using var anonymous = WhatsAppAttentionJourney.Client(host);
        var id = await StageDueBroadcastAsync(host, owner, anonymous, "Promo devuelta", "promo_devuelta", WhatsAppAttentionJourney.NewPhone());
        var nowUtc = host.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        await using var scope = host.Services.CreateAsyncScope();
        using var entered = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        var repository = scope.ServiceProvider.GetRequiredService<IWhatsAppBroadcastRepository>();

        await OnPendingAsync(recipient => recipient.MarkQueued(Guid.NewGuid(), nowUtc, 1));
        await using (var copy = host.Services.CreateAsyncScope())
        {
            using var _ = copy.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
            var db = copy.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await copy.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            {
                (await db.Set<WhatsAppBroadcastRecipient>().AsTracking().SingleAsync(value => value.BroadcastId == id, ct)).ReturnToPending(nowUtc);
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
        }

        await OnPendingAsync(recipient => Assert.Equal((WhatsAppRecipientStatus.Pending, null), (recipient.Status, recipient.OutboxMessageId)));

        async Task OnPendingAsync(Action<WhatsAppBroadcastRecipient> use) =>
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            {
                use(Assert.Single(await repository.ListPendingAsync(id, 5, ct)));
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_tracked_campaign_is_refreshed_after_another_scope_dispatches(bool checkVersion)
    {
        await using var host = MetaHost(new FakeMeta());
        using var owner = WhatsAppAttentionJourney.Client(host);
        var (_, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        using var anonymous = WhatsAppAttentionJourney.Client(host);
        var id = await StageDueBroadcastAsync(host, owner, anonymous, "Promo anterior", "promo_anterior",
            WhatsAppAttentionJourney.NewPhone());
        await using var scope = host.Services.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        using var entered = sp.GetRequiredService<ITenantScope>().Enter(tenantId);
        var db = sp.GetRequiredService<ApplicationDbContext>();
        var old = await db.Set<WhatsAppBroadcast>().AsTracking().SingleAsync(x => x.Id == id, Ct);
        var version = old.Version;
        await DispatchAsync(host);
        var fresh = await db.Set<WhatsAppBroadcast>().AsNoTracking().SingleAsync(x => x.Id == id, Ct);
        Assert.NotEqual(version, fresh.Version);
        Assert.NotEqual(old.Status, fresh.Status);
        Task<Result> ReadAsync() => sp.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            var current = await sp.GetRequiredService<IWhatsAppBroadcastRepository>().GetForUpdateAsync(id, checkVersion ? version : null, ct);
            Assert.Same(old, current);
            Assert.Equal(fresh.Status, current!.Status);
            Assert.Equal(fresh.Version, current.Version);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        if (checkVersion)
            await Assert.ThrowsAsync<ConcurrencyConflictException>(ReadAsync);
        else
            Assert.True((await ReadAsync()).IsSuccess);
    }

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
    [InlineData(false, false, false)]
    [InlineData(true, false, false)]
    [InlineData(true, true, false)]
    [InlineData(true, false, true)]
    [InlineData(true, true, true)]
    public async Task A_deadline_after_enqueue_prevents_the_post_and_releases_only_the_unsent_recipient(
        bool expireOutbox, bool loseNotification, bool loseClosing)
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

        if (!loseClosing) await DeliverAsync(host);
        if (loseNotification && !loseClosing)
        {
            await using var scope = host.Services.CreateAsyncScope();
            using var entered = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
            var service = scope.ServiceProvider.GetRequiredService<IWhatsAppBroadcastDispatchService>();
            Assert.True((await service.PauseNextAsync(Ct, new TriggerWhatsAppBroadcast(tenantId, id, revision, Closing: true))).IsSuccess);
        }
        // Con el cierre y el resultado perdidos, nada la vuelve a mirar hasta que arranca una copia.
        if (loseClosing) await RecoverAsync(host, tenantId);
        else await DispatchAsync(host);
        var detail = await DetailAsync(owner, id);
        Assert.Equal(0, meta.Count(phone, "promo_limite"));
        Assert.Equal("Paused", Status(detail));
        Assert.Equal("Pending", Assert.Single(Recipients(detail)).Item2);
        Assert.Equal(0, await QueuedCountAsync(host, tenantId, id));
        if (!loseClosing) return;

        // El 100 % estaba en cola, sin señal de cierre, con el drenaje detenido o su resultado sin notificar.
        var paused = detail.GetProperty("broadcast");
        Assert.True(paused.GetProperty("canReschedule").GetBoolean());
        Assert.Equal(1, paused.GetProperty("pending").GetInt32());
        Assert.Equal(0, paused.GetProperty("queued").GetInt32());
        await DispatchAsync(host);
        var start = host.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime.AddHours(1);
        var request = new { version = paused.GetProperty("version").GetUInt32(), scheduledAtUtc = start };
        var scheduled = await JsonAsync(WhatsAppAttentionJourney.PostAsync(owner,
            $"/api/organization/whatsapp/broadcasts/{id}/reschedule", request, Ct));
        Assert.Equal(revision + 1, scheduled.GetProperty("scheduleRevision").GetInt32());
        Assert.Equal("Scheduled", scheduled.GetProperty("status").GetString());
        Assert.Equal(0, meta.Count(phone, "promo_limite"));
    }

    /// <summary>
    /// El cierre retira lo que nadie tomó, concilia lo que terminó y deja quieto lo que otra copia tiene reservado: vuelve a mirarlo cuando esa
    /// reserva se resuelve, sin que nadie lo busque. También si el cierre se perdió y lo retoma el arranque.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_close_recovers_only_safe_recipients_and_comes_back_for_what_another_replica_reserved(bool lost)
    {
        var meta = new FakeMeta();
        await using var host = MetaHost(meta);
        using var owner = WhatsAppAttentionJourney.Client(host);
        var (_, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        using var anonymous = WhatsAppAttentionJourney.Client(host);
        var phones = Enumerable.Range(0, 4).Select(_ => WhatsAppAttentionJourney.NewPhone()).ToArray();
        var id = await StageDueBroadcastAsync(host, owner, anonymous, "Promo mixta", "promo_mixta", phones);
        await DispatchAsync(host);

        var lease = Guid.NewGuid();
        var revision = 0;
        await using (var scope = host.Services.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            using var entered = services.GetRequiredService<ITenantScope>().Enter(tenantId);
            var repo = services.GetRequiredService<IWhatsAppBroadcastRepository>();
            var db = services.GetRequiredService<ApplicationDbContext>();
            await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            {
                var campaign = await repo.GetForUpdateAsync(id, null, ct);
                var ids = (await repo.ListQueuedAsync(id, null, 5, ct)).Select(r => r.OutboxMessageId!.Value).ToArray();
                var rows = await db.OutboxMessages.Where(m => ids.Contains(m.Id)).OrderBy(m => m.Id).ToArrayAsync(ct);
                Assert.Equal(4, rows.Length);
                var nowUtc = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
                var leases = new[] { Guid.NewGuid(), Guid.NewGuid(), lease };
                for (var i = 0; i < leases.Length; i++)
                    Assert.Equal(OutboxClaimResult.Claimed, rows[i].TryClaim(leases[i], nowUtc, TimeSpan.FromMinutes(2), 3));
                Assert.True(rows[0].TryComplete(leases[0], OutboxAttemptOutcome.Accepted, "wamid.accepted", null, nowUtc, TimeSpan.FromSeconds(1), 3));
                Assert.True(rows[1].TryComplete(leases[1], OutboxAttemptOutcome.Uncertain, null, null, nowUtc, TimeSpan.FromSeconds(1), 3));
                revision = campaign!.ScheduleRevision;
                db.Entry(campaign).Property(row => row.EffectiveSendUntilUtc).CurrentValue = nowUtc;
                services.GetRequiredService<ISecurityEventRepository>().Add(SecurityEvent.ForTenantFeatures(
                    AuditActorKind.System, Guid.Empty, tenantId, "Mixed delivery deadline fixture", nowUtc));
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
        }

        if (lost) await RecoverAsync(host, tenantId);
        else await SignalQueue.ConsumeAsync(host, new TriggerWhatsAppBroadcast(tenantId, id, revision, Closing: true), Ct);
        var waiting = (await DetailAsync(owner, id)).GetProperty("broadcast");
        Assert.Equal(1, waiting.GetProperty("queued").GetInt32());
        Assert.Equal(1, waiting.GetProperty("pending").GetInt32());
        Assert.False(waiting.GetProperty("canReschedule").GetBoolean());

        await using (var scope = host.Services.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            using var entered = services.GetRequiredService<ITenantScope>().Enter(tenantId);
            await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            {
                var db = services.GetRequiredService<ApplicationDbContext>();
                var held = await db.OutboxMessages.SingleAsync(m => m.TenantId == tenantId && m.LeaseId == lease, ct);
                Assert.True(held.TryRelease(lease));
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
        }
        await DispatchAsync(host, TimeSpan.FromMinutes(6));
        var detail = await DetailAsync(owner, id);
        Assert.True(detail.GetProperty("broadcast").GetProperty("canReschedule").GetBoolean());
        Assert.Equal(new[] { "Pending", "Pending", "Sent", "Uncertain" }, Recipients(detail).Select(r => r.Item2).Order().ToArray());
        Assert.All(phones, phone => Assert.Equal(0, meta.Count(phone, "promo_mixta")));
    }

    [Fact]
    public async Task An_ambiguous_meta_response_is_never_put_back_on_the_broadcast_queue()
    {
        var meta = new MissingReceiptMeta();
        await using var host = SignalHost()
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

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_reservation_that_ends_before_the_post_waits_its_turn_and_never_sends_twice(bool anotherCopyTookIt)
    {
        var meta = new FakeMeta();
        var clock = new BroadcastWindowClock();
        var pause = new DeliveryPause();
        await using var original = MetaHost(meta);
        await using var host = original.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.Replace(ServiceDescriptor.Singleton<TimeProvider>(clock));
            services.AddScoped<WhatsAppBroadcastDeliveryService>();
            services.AddScoped<IWhatsAppBroadcastDeliveryService>(provider =>
                new PausedDeliveryService(provider.GetRequiredService<WhatsAppBroadcastDeliveryService>(), pause));
        }));
        using var owner = WhatsAppAttentionJourney.Client(host);
        var (_, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        using var anonymous = WhatsAppAttentionJourney.Client(host);
        var phone = WhatsAppAttentionJourney.NewPhone();
        var id = await StageDueBroadcastAsync(host, owner, anonymous, "Promo reserva", "promo_reserva", phone);
        await DispatchAsync(host);
        var queued = Assert.Single(await QueuedAsync(host), value => value.Message.BroadcastId == id).Row;

        // La copia se detiene entre el último control y el POST hasta que vence su reserva. Otra puede haberla visto vencida.
        pause.BroadcastId = id;
        pause.Meanwhile = async () =>
        {
            clock.Offset += TimeSpan.FromMinutes(6);
            if (anotherCopyTookIt) await DeliverAsync(host);
        };
        await DeliverAsync(host);
        Assert.Null(pause.Meanwhile);
        Assert.Equal(0, meta.Count(phone, "promo_reserva"));

        await using (var read = host.Services.CreateAsyncScope())
        {
            var held = await read.ServiceProvider.GetRequiredService<ApplicationDbContext>().OutboxMessages.AsNoTracking()
                .SingleAsync(row => row.Id == queued.Id, Ct);
            // Quien la encontró vencida no sabe que nunca salió: para esa copia queda «Sin confirmar», y nadie la repite.
            Assert.Equal((anotherCopyTookIt ? OutboxStatus.Uncertain : OutboxStatus.Pending, (Guid?)null), (held.Status, held.LeaseId));
            if (!anotherCopyTookIt) Assert.Equal((0, WhatsAppCloudClient.ReservationEndedCode), (held.Attempts, held.LastErrorCode));
        }

        await OutboxRows.MakeDueAsync(host.Services, queued.Id, Ct);
        await DeliverAsync(host);
        await DispatchAsync(host);
        await DeliverAsync(host);
        Assert.Equal(anotherCopyTookIt ? 0 : 1, meta.Count(phone, "promo_reserva"));
        Assert.Equal((WhatsAppBroadcastStatus.Sent, null, anotherCopyTookIt ? "Uncertain" : "Sent"), await BroadcastStateAsync(host, tenantId, id));
    }

    /// <summary>Lo que pasa una sola vez entre el último control de un envío de <see cref="BroadcastId"/> y su POST.</summary>
    private sealed class DeliveryPause
    {
        internal Guid BroadcastId;
        internal Func<Task>? Meanwhile;
    }

    private sealed class PausedDeliveryService(IWhatsAppBroadcastDeliveryService inner, DeliveryPause pause) : IWhatsAppBroadcastDeliveryService
    {
        public async Task<Result<WhatsAppBroadcastPermit>> CheckAsync(Guid outboxMessageId, WhatsAppOutboundMessage message, CancellationToken ct)
        {
            var permit = await inner.CheckAsync(outboxMessageId, message, ct);
            if (message.BroadcastId == pause.BroadcastId && Interlocked.Exchange(ref pause.Meanwhile, null) is { } meanwhile) await meanwhile();
            return permit;
        }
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

using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Configuration.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Caching;
using ArquitecturaBaseMultitenant.Infrastructure.Messaging;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>
/// Comprueba el ritmo máximo de despacho por número de WhatsApp en difusiones (KAN-108): espaciado por segundo en cola
/// (80 MPS estándar / 20 MPS coexistencia, continuando la cola entre tandas), límite compartido sin bloquear hilos al salir
/// con respaldo PostgreSQL y despertar temprano de <see cref="IOutboxDrain"/> sin esperar una señal lejana.
/// </summary>
public sealed class WhatsAppBroadcastPacingTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static int _nextNumberRange = 99;

    [Fact]
    public async Task Enqueue_spaces_standard_at_80_and_coexistence_at_20_per_second_and_continues_tail()
    {
        await using var factory = new ApiFactory { BackgroundJobs = false };
        await factory.InitializeAsync();
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 11, 29, 14, 0, 0, 250, TimeSpan.Zero));
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var second1 = new DateTime(2026, 11, 29, 14, 0, 1, DateTimeKind.Utc);
        var second2 = second1.AddSeconds(1);
        var second3 = second2.AddSeconds(1);

        var (stdTenantId, _) = await SeedBroadcastScenarioAsync(factory, coexistence: false, subscribedCount: 170, unsubscribedCount: 2, nowUtc);
        var (coexTenantId, _) = await SeedBroadcastScenarioAsync(factory, coexistence: true, subscribedCount: 45, unsubscribedCount: 1, nowUtc);

        using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(clock);
            services.RemoveAll<IWhatsAppTemplateClient>();
            services.AddSingleton<IWhatsAppTemplateClient>(new UnlimitedTemplateClient());
        }));
        using var _ = host.CreateClient();

        // Difusión estándar (80 MPS): 170 inscriptos + 2 dados de baja (no consumen turno) => 80 + 80 + 10.
        await using (var scope = host.Services.CreateAsyncScope())
        {
            var tenantScope = scope.ServiceProvider.GetRequiredService<ITenantScope>();
            var dispatch = scope.ServiceProvider.GetRequiredService<IWhatsAppBroadcastDispatchService>();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            using (tenantScope.Enter(stdTenantId))
                Assert.Equal(WhatsAppBroadcastStep.Advanced, (await dispatch.DispatchNextAsync(Ct)).Value);

            var stdScheduled = await db.OutboxMessages.AsNoTracking()
                .Where(m => m.TenantId == stdTenantId && m.Channel == "whatsapp" && m.Priority == OutboxPriority.Notice)
                .OrderBy(m => m.NextAttemptAtUtc)
                .Select(m => m.NextAttemptAtUtc!.Value)
                .ToArrayAsync(Ct);
            Assert.Equal(170, stdScheduled.Length);
            Assert.Equal(80, stdScheduled.Count(t => t == nowUtc));
            Assert.Equal(80, stdScheduled.Count(t => t == second1));
            Assert.Equal(10, stdScheduled.Count(t => t == second2));

            // Un aviso de WhatsApp de la organización que no es de una difusión (una invitación, por ejemplo), programado para
            // dentro de diez minutos, no corre la cola de las difusiones.
            using (tenantScope.Enter(stdTenantId))
                await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
                {
                    var notBeforeUtc = nowUtc.AddMinutes(10);
                    scope.ServiceProvider.GetRequiredService<IOutbox>().Enqueue("whatsapp", "{}",
                        options: new OutboxEnqueueOptions(TenantId: stdTenantId,
                            NotBeforeUtc: notBeforeUtc, DiscardAfterUtc: notBeforeUtc.AddDays(1)));
                    return Task.FromResult(Result.Success());
                }, CommitPolicy.OnSuccess, Ct);

            // Una segunda difusión del mismo número retoma la cola en second2 (llevaba 10) antes de pasar a second3.
            await AddBroadcastAsync(scope.ServiceProvider, stdTenantId, customerCount: 85, nowUtc);
            using (tenantScope.Enter(stdTenantId))
                Assert.Equal(WhatsAppBroadcastStep.Advanced, (await dispatch.DispatchNextAsync(Ct)).Value);

            var afterSecond = await db.OutboxMessages.AsNoTracking()
                .Where(m => m.TenantId == stdTenantId && m.Channel == "whatsapp" && m.Priority == OutboxPriority.Notice)
                .Select(m => m.NextAttemptAtUtc!.Value)
                .ToArrayAsync(Ct);
            Assert.Equal(256, afterSecond.Length);
            Assert.Equal(80, afterSecond.Count(t => t == second2));
            Assert.Equal(15, afterSecond.Count(t => t == second3));
        }

        // Difusión en coexistencia (20 MPS): 45 inscriptos => 20 + 20 + 5.
        await using (var scope = host.Services.CreateAsyncScope())
        {
            var tenantScope = scope.ServiceProvider.GetRequiredService<ITenantScope>();
            var dispatch = scope.ServiceProvider.GetRequiredService<IWhatsAppBroadcastDispatchService>();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            using (tenantScope.Enter(coexTenantId))
                Assert.Equal(WhatsAppBroadcastStep.Advanced, (await dispatch.DispatchNextAsync(Ct)).Value);

            var coexScheduled = await db.OutboxMessages.AsNoTracking()
                .Where(m => m.TenantId == coexTenantId && m.Channel == "whatsapp" && m.Priority == OutboxPriority.Notice)
                .Select(m => m.NextAttemptAtUtc!.Value)
                .ToArrayAsync(Ct);
            Assert.Equal(45, coexScheduled.Length);
            Assert.Equal(20, coexScheduled.Count(t => t == nowUtc));
            Assert.Equal(20, coexScheduled.Count(t => t == second1));
            Assert.Equal(5, coexScheduled.Count(t => t == second2));
        }
    }

    [Fact]
    public async Task Dispatch_pacer_defers_over_coexistence_limit_without_losing_attempts_and_allows_direct_replies()
    {
        await using var factory = new ApiFactory { BackgroundJobs = false };
        await factory.InitializeAsync();

        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 11, 29, 15, 0, 0, 200, TimeSpan.Zero));
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var (tenantId, phoneNumberId) = await SeedBroadcastScenarioAsync(factory, coexistence: true, subscribedCount: 0, unsubscribedCount: 0, nowUtc);
        var httpHandler = new RecordingMetaHandler();

        using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(clock);
        }));
        using var _ = host.CreateClient();

        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var db = services.GetRequiredService<ApplicationDbContext>();
        var protector = services.GetRequiredService<IPayloadProtector>();
        var ordering = services.GetRequiredService<OutboxOrderingKeyHasher>();
        var channelId = await db.Set<WhatsAppChannel>().AsNoTracking()
            .Where(c => c.OrganizationId == tenantId)
            .Select(c => c.Id)
            .SingleAsync(Ct);

        // Usa explícitamente el respaldo durable PostgreSQL (platform."RateLimitCounters") además del límite de 20 MPS.
        using var http = new HttpClient(httpHandler) { BaseAddress = new Uri("https://graph.example.test/") };
        var credentials = new WhatsAppChannelCredentials(services.GetRequiredService<IWhatsAppChannelReader>(),
            services.GetRequiredService<IWhatsAppTokenProtector>());
        var pacer = new WhatsAppBroadcastPacer(clock, db, new DurableOnlySecondWindowCounter());
        var client = new WhatsAppCloudClient(http, Options.Create(new WhatsAppOptions()), clock, credentials,
            NullLogger<WhatsAppCloudClient>.Instance, module: null, pacer: pacer);
        var sender = new WhatsAppChannelSender(client);

        // Encola 25 avisos de difusión vencidos a la vez en el segundo :00 + 1 respuesta 1:1 directa (Reply).
        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            var outbox = new Outbox(db, protector, clock, [sender], ordering);
            for (var i = 1; i <= 25; i++)
            {
                var payload = new WhatsAppOutboundMessage(phoneNumberId, $"+549115551{i:D4}", "promo_pacer", "es_AR", [],
                    ChannelId: channelId, BroadcastOrganizationId: tenantId);
                outbox.Enqueue("whatsapp", JsonSerializer.Serialize(payload),
                    options: payload.QueueOptions(OutboxPriority.Notice, nowUtc.AddHours(24)));
            }
            var reply = new WhatsAppOutboundMessage(phoneNumberId, "+5491155599999", string.Empty, string.Empty, [],
                Body: "Respuesta directa", ReplyExpiresAtUtc: nowUtc.AddHours(1), ChannelId: channelId);
            outbox.Enqueue("whatsapp", JsonSerializer.Serialize(reply), options: reply.QueueOptions(OutboxPriority.Reply, nowUtc.AddHours(1)));
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        var processor = new OutboxDeliveryProcessor(services.GetRequiredService<IServiceScopeFactory>(), protector,
            clock, Options.Create(new OutboxOptions { BatchSize = 100 }), NullLogger<OutboxDeliveryProcessor>.Instance);

        for (var i = 0; i < 30; i++)
            await processor.ProcessOnceAsync([sender], Ct);

        // 1 respuesta 1:1 (prioritaria) + exactamente 20 difusiones salieron en el segundo :00; las 5 restantes se postergaron.
        Assert.Equal(21, httpHandler.SentCount);
        var messages = await db.OutboxMessages.AsNoTracking()
            .Where(m => m.Channel == "whatsapp")
            .ToArrayAsync(Ct);
        var sentCount = messages.Count(m => m.Status == OutboxStatus.Sent);
        var deferred = messages.Where(m => m.Status == OutboxStatus.Pending).ToArray();
        Assert.Equal(21, sentCount);
        Assert.Equal(5, deferred.Length);
        Assert.All(deferred, msg =>
        {
            Assert.Equal(0, msg.Attempts);
            Assert.Equal(WhatsAppCloudClient.BroadcastRateLimitCode, msg.LastErrorCode);
            Assert.Equal(new DateTime(2026, 11, 29, 15, 0, 1, DateTimeKind.Utc), msg.NextAttemptAtUtc);
        });

        // Al pasar al segundo UTC siguiente (:01), salen las 5 pendientes sin esperar backoff.
        clock.Advance(TimeSpan.FromSeconds(1));
        for (var i = 0; i < 10; i++)
            if (await processor.ProcessOnceAsync([sender], Ct) == 0) break;

        Assert.Equal(26, httpHandler.SentCount);
        Assert.Equal(26, await db.OutboxMessages.AsNoTracking().CountAsync(m => m.Channel == "whatsapp" && m.Status == OutboxStatus.Sent, Ct));

        // Comprueba también el contador compartido real en Redis (script Lua atómico por segundo).
        var redisCounter = services.GetRequiredService<ISecondWindowCounter>();
        var redisKey = "wa-bc-mps:redis-test:" + Guid.NewGuid().ToString("N");
        var redisExpiry = TimeProvider.System.GetUtcNow().UtcDateTime.AddSeconds(5);
        for (var i = 0; i < 20; i++)
            Assert.True(await redisCounter.TryAdmitAsync(redisKey, 20, redisExpiry, Ct));
        Assert.False(await redisCounter.TryAdmitAsync(redisKey, 20, redisExpiry, Ct));
    }

    [Fact]
    public async Task OutboxDrain_wakes_on_next_second_slot_inside_short_wait_threshold()
    {
        await using var factory = new ApiFactory { BackgroundJobs = false };
        await factory.InitializeAsync();
        using var _ = factory.CreateClient();

        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 11, 29, 16, 0, 0, 0, TimeSpan.Zero));
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var secondSlot = nowUtc.AddSeconds(1);

        var handler = new RecordingMetaHandler();
        using var testHost = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(clock);
            services.RemoveAll<IChannelSender>();
            services.AddScoped<IChannelSender>(_ => new StaticChannelSender("email", handler));
        }));
        using var client = testHost.CreateClient();
        await using var scope = testHost.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var db = services.GetRequiredService<ApplicationDbContext>();
        var protector = services.GetRequiredService<IPayloadProtector>();
        var ordering = services.GetRequiredService<OutboxOrderingKeyHasher>();

        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            var outbox = new Outbox(db, protector, clock, [new StaticChannelSender("email", handler)], ordering);
            outbox.Enqueue("email", "first", options: new OutboxEnqueueOptions(DiscardAfterUtc: nowUtc.AddHours(24), NotBeforeUtc: nowUtc));
            outbox.Enqueue("email", "second", options: new OutboxEnqueueOptions(DiscardAfterUtc: secondSlot.AddHours(24), NotBeforeUtc: secondSlot));
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);

        var drain = new OutboxDrain(
            services.GetRequiredService<IServiceScopeFactory>(),
            clock,
            Options.Create(new OutboxOptions { BatchSize = 10 }),
            []);

        var draining = drain.DrainAsync(Ct);
        await handler.WaitForCountAsync(1, Ct);
        Assert.Equal(1, handler.SentCount);

        // Antes de completar el segundo :01 no sale; luego avanza el reloj simulado en pasos cortos (<= 10 s) y despierta solo.
        clock.Advance(TimeSpan.FromMilliseconds(500));
        await Task.Delay(50, Ct);
        Assert.Equal(1, handler.SentCount);

        for (var step = 0; step < 16 && handler.SentCount < 2; step++)
        {
            clock.Advance(TimeSpan.FromMilliseconds(250));
            await Task.Delay(50, Ct);
        }
        await draining;
        Assert.Equal(2, handler.SentCount);
        Assert.True(clock.GetUtcNow().UtcDateTime - nowUtc < TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task A_repeated_closing_trigger_withdraws_two_thousand_queued_notices_without_stopping_another_organization()
    {
        await using var factory = new ApiFactory { BackgroundJobs = false };
        await factory.InitializeAsync();
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 11, 29, 15, 0, 0, TimeSpan.Zero));
        var now = clock.GetUtcNow().UtcDateTime;
        var (first, _) = await SeedBroadcastScenarioAsync(factory, true, 2000, 0, now);
        using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.Replace(ServiceDescriptor.Singleton<TimeProvider>(clock));
            services.Replace(ServiceDescriptor.Singleton<IWhatsAppTemplateClient>(new UnlimitedTemplateClient()));
        }));
        using var client = host.CreateClient();
        var open = await RunAsync(first);
        await using var scope = host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var notices = db.OutboxMessages.AsNoTracking().Where(m => m.Channel == "whatsapp" && m.Priority == OutboxPriority.Notice);
        var slots = await notices.Where(m => m.TenantId == first).Select(m => m.NextAttemptAtUtc).ToArrayAsync(Ct);
        Assert.Equal(2000, slots.Length);
        Assert.Equal(100, slots.Distinct().Count());
        Assert.All(slots.GroupBy(t => t), second => Assert.Equal(20, second.Count()));

        clock.Advance(TimeSpan.FromDays(1));
        var (second, _) = await SeedBroadcastScenarioAsync(factory, false, 1, 0, clock.GetUtcNow().UtcDateTime);
        var close = open with { Closing = true };
        await Task.WhenAll(RunAsync(first, close), RunAsync(second));
        await RunAsync(first, close);
        await RunAsync(first, open);

        Assert.Equal(2000, await notices.CountAsync(m => m.TenantId == first && m.Status == OutboxStatus.Cancelled
            && m.NextAttemptAtUtc == null && m.EncryptedPayload == "", Ct));
        Assert.False(await notices.AnyAsync(m => m.TenantId == first && m.NextAttemptAtUtc != null, Ct));
        Assert.Equal(1, await notices.CountAsync(m => m.TenantId == second && m.Status == OutboxStatus.Pending, Ct));
        using var access = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(first);
        var paused = await db.Set<WhatsAppBroadcast>().AsNoTracking().SingleAsync(Ct);
        Assert.Equal(WhatsAppBroadcastPauseReason.WindowExpired, paused.PausedReason);
        Assert.Equal(2000, await db.Set<WhatsAppBroadcastRecipient>().AsNoTracking().CountAsync(r =>
            r.Status == WhatsAppRecipientStatus.Pending && r.OutboxMessageId == null && r.SentAtUtc == null, Ct));

        async Task<TriggerWhatsAppBroadcast> RunAsync(Guid tenant, TriggerWhatsAppBroadcast? trigger = null)
        {
            await using var turn = host.Services.CreateAsyncScope();
            var services = turn.ServiceProvider;
            using var entered = services.GetRequiredService<ITenantScope>().Enter(tenant);
            var broadcast = await services.GetRequiredService<ApplicationDbContext>().Set<WhatsAppBroadcast>().AsNoTracking().SingleAsync(Ct);
            var message = trigger ?? new TriggerWhatsAppBroadcast(tenant, broadcast.Id, broadcast.ScheduleRevision);
            Assert.True((await services.GetRequiredService<IWhatsAppBroadcastTriggerService>().ConsumeAsync(message, Ct)).IsSuccess);
            return message;
        }
    }

    internal static async Task<(Guid TenantId, string PhoneNumberId)> SeedBroadcastScenarioAsync(
        ApiFactory factory, bool coexistence, int subscribedCount, int unsubscribedCount, DateTime nowUtc)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var context = services.GetRequiredService<ApplicationDbContext>();
        var unitOfWork = services.GetRequiredService<IUnitOfWork>();
        var tenantScope = services.GetRequiredService<ITenantScope>();
        var tokenProtector = services.GetRequiredService<IWhatsAppTokenProtector>();

        var tenant = Tenant.CreateBusiness("Pacing " + Guid.NewGuid().ToString("N")[..8], requiresApproval: false);
        Assert.True(tenant.Activate().IsSuccess);
        var phoneNumberId = "pn-" + Guid.NewGuid().ToString("N")[..12];
        var wabaId = "waba-" + Guid.NewGuid().ToString("N")[..10];
        var channel = WhatsAppChannel.Connect(tenant.Id, null, phoneNumberId, wabaId,
            PhoneNumber.Create("+5491140000001").Value, "Pacing Biz", coexistence, hasPayment: true,
            WhatsAppChannelSource.Signup, "America/Argentina/Buenos_Aires", nowUtc);
        channel.ProtectSecrets(tokenProtector.Protect(channel.Id, "token-fixture"), null);

        await unitOfWork.ExecuteInTransactionAsync(_ =>
        {
            context.Tenants.Add(tenant);
            context.Set<WhatsAppChannel>().Add(channel);
            context.Set<SecurityEvent>().Add(SecurityEvent.ForTenantFeatures(AuditActorKind.System, Guid.Empty, tenant.Id, "Test setup.", nowUtc));
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);

        using (tenantScope.Enter(tenant.Id))
        {
            await unitOfWork.ExecuteInTransactionAsync(_ =>
            {
                context.Set<TenantFeature>().Add(TenantFeature.Create(tenant.Id, WhatsAppFeature.Key, true, TenantFeatureSource.Manual, null).Value);
                context.Set<SecurityEvent>().Add(SecurityEvent.ForTenantFeatures(AuditActorKind.System, Guid.Empty, tenant.Id, "Enable WhatsApp.", nowUtc));
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, Ct);
        }

        if (subscribedCount + unsubscribedCount > 0)
            await AddBroadcastAsync(services, tenant.Id, subscribedCount, nowUtc, unsubscribedCount);

        return (tenant.Id, phoneNumberId);
    }

    /// <summary>
    /// Una difusión inmediata a contactos nuevos, con el plazo entero o hasta <paramref name="sendUntilUtc"/>. Con <paramref name="notify"/>
    /// deja sus avisos de inicio y de cierre, como al crearla desde la pantalla; con <paramref name="startsIn"/> queda programada para después.
    /// </summary>
    internal static async Task<Guid> AddBroadcastAsync(IServiceProvider services, Guid tenantId, int customerCount,
        DateTime nowUtc, int unsubscribedCount = 0, DateTime? sendUntilUtc = null, bool notify = false, TimeSpan startsIn = default,
        TimeSpan? validity = null)
    {
        var context = services.GetRequiredService<ApplicationDbContext>();
        var unitOfWork = services.GetRequiredService<IUnitOfWork>();
        var tenantScope = services.GetRequiredService<ITenantScope>();
        var usd = CurrencyCode.Create("USD").Value;
        var wabaId = await context.Set<WhatsAppChannel>().AsNoTracking()
            .Where(c => c.OrganizationId == tenantId)
            .Select(c => c.WabaId)
            .SingleAsync(Ct);

        var broadcastId = Guid.Empty;
        using var entered = tenantScope.Enter(tenantId);
        await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var template = WhatsAppTemplate.Create("Promo Pacer " + Guid.NewGuid().ToString("N")[..6], "es-AR",
                WhatsAppTemplateCategory.Marketing, "Hola a todos.", []);
            context.Set<WhatsAppTemplate>().Add(template);
            var state = WhatsAppTemplateState.CreateIssued(wabaId, template.MetaName, template.MetaLanguage, WhatsAppTemplateCategory.Marketing, nowUtc);
            state.Apply("tmpl-" + Guid.NewGuid().ToString("N")[..8], WhatsAppTemplateStatus.Approved, WhatsAppTemplateCategory.Marketing, null, nowUtc);
            context.Set<WhatsAppTemplateState>().Add(state);

            var broadcast = WhatsAppBroadcast.Create("Difusión", template.Id, template.Name, [],
                WhatsAppAudienceKind.AllAccepting, null, startsIn > TimeSpan.Zero ? nowUtc + startsIn : null, customerCount + unsubscribedCount,
                new Money(1m, usd));
            Assert.True(broadcast.ConfigureWindow(nowUtc + startsIn, sendUntilUtc, validity ?? TimeSpan.FromHours(24)).IsSuccess);
            context.Set<WhatsAppBroadcast>().Add(broadcast);
            broadcastId = broadcast.Id;

            // Cada llamada usa su propio rango: dos difusiones de la misma organización no repiten números ((TenantId, WaId) es único).
            var offset = Interlocked.Increment(ref _nextNumberRange);
            for (var i = 0; i < customerCount + unsubscribedCount; i++)
            {
                var phone = PhoneNumber.Create($"+54911{offset:D3}{i + 1:D5}").Value;
                var customer = WhatsAppCustomer.Create(phone, nowUtc);
                customer.ChangeConsent(i < customerCount ? WhatsAppConsent.Accepted : WhatsAppConsent.Unsubscribed,
                    WhatsAppConsentSource.Manual, nowUtc);
                context.Set<WhatsAppCustomer>().Add(customer);
                context.Set<WhatsAppBroadcastRecipient>().Add(WhatsAppBroadcastRecipient.Create(broadcast.Id, customer.Id, phone, nowUtc));
            }
            if (notify) await services.GetRequiredService<WhatsAppBroadcastTriggerIssuer>().ScheduleAsync(broadcast, ct);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        return broadcastId;
    }

    internal sealed class UnlimitedTemplateClient : IWhatsAppTemplateClient
    {
        public Task<Result<WhatsAppMetaTemplate>> CreateAsync(string wabaId, string token, WhatsAppTemplateSubmission submission, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<Result> DeleteAsync(string wabaId, string token, string metaName, string metaTemplateId, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<Result<IReadOnlyList<WhatsAppMetaTemplate>>> ListAsync(string wabaId, string token, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<Result<int?>> GetMessagingLimitAsync(string phoneNumberId, string token, CancellationToken ct) =>
            Task.FromResult(Result.Success<int?>(null));
    }

    private sealed class RecordingMetaHandler : HttpMessageHandler
    {
        private readonly ConcurrentQueue<TaskCompletionSource> _waiters = new();
        private int _sentCount;
        public int SentCount => Volatile.Read(ref _sentCount);

        public async Task WaitForCountAsync(int expected, CancellationToken ct)
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(10));
            while (SentCount < expected)
            {
                var tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                _waiters.Enqueue(tcs);
                if (SentCount >= expected) return;
                await tcs.Task.WaitAsync(timeout.Token);
            }
        }

        public void RecordOne()
        {
            Interlocked.Increment(ref _sentCount);
            while (_waiters.TryDequeue(out var tcs)) tcs.TrySetResult();
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            RecordOne();
            var wamid = "wamid.pacer." + Guid.NewGuid().ToString("N");
            var response = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new { messages = new[] { new { id = wamid } } }),
            };
            return Task.FromResult(response);
        }
    }

    private sealed class StaticChannelSender(string key, RecordingMetaHandler recorder) : IChannelSender
    {
        public string Key => key;
        public Task SendAsync(string payload, CancellationToken cancellationToken)
        {
            recorder.RecordOne();
            return Task.CompletedTask;
        }
    }
}

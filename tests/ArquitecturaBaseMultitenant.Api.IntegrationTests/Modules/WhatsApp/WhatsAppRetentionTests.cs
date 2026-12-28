using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Platform;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Seed;
using ArquitecturaBaseMultitenant.Infrastructure.Scheduling;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Npgsql;
using RetentionJob = ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Retention.WhatsAppMessageRetentionJob;
namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

public sealed class WhatsAppRetentionTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    [Fact]
    public async Task Server_received_age_expires_at_90_days_in_batches_even_when_Meta_time_is_in_the_future_and_channel_is_off()
    {
        await using var host = WhatsAppPrivacyFixture.Host(factory);
        var messages = Enumerable.Range(0, 205).Select(index => Message(91, index % 2 == 0)).Concat([Message(89, true), Message(90, true), Message(91, false)]).ToArray();
        var pending = OutboxMessage.Enqueue("whatsapp", "keep-encrypted-delivery", WhatsAppPrivacyFixture.NowUtc.AddDays(-100), discardAfterUtc: WhatsAppPrivacyFixture.NowUtc.AddDays(1));
        await WhatsAppPrivacyFixture.TransactionAsync(host.Services, (services, _) =>
        { var db = services.GetRequiredService<ApplicationDbContext>(); db.AddRange(messages); db.Add(pending); return Task.CompletedTask; }, Ct);
        var expected = Snapshot(messages[205]);
        await using (var scope = host.Services.CreateAsyncScope())
        {
            Assert.False(scope.ServiceProvider.GetRequiredService<IWhatsAppAvailability>().IsEnabled);
            var service = scope.ServiceProvider.GetRequiredService<IWhatsAppMessageRetentionService>();
            var plan = await service.PlanExpiredMessagesAsync([], Ct);
            Assert.True(plan.IsSuccess);
            Assert.Equal(100, plan.Value.MessageIds.Count);
            Assert.Equal(100, (await service.PurgeExpiredMessagesAsync(plan.Value.MessageIds, Ct)).Value.Count);
        }
        var worker = new RetentionJob(host.Services.GetRequiredService<IServiceScopeFactory>(),
            host.Services.GetRequiredService<ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs.TenantJobRunner>(), NullLogger<RetentionJob>.Instance);
        Assert.True(await worker.RunOnceAsync(Ct) >= 107); Assert.Equal(0, await worker.RunOnceAsync(Ct));
        await using var read = host.Services.CreateAsyncScope(); var database = read.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var ids = messages.Select(value => value.Id).ToArray();
        var rows = await database.Set<WhatsAppMessage>().AsNoTracking().Where(value => ids.Contains(value.Id)).ToArrayAsync(Ct);
        var survivor = Assert.Single(rows);
        Assert.Equal((messages[205].Id, expected, "encrypted-human-text"), (survivor.Id, Snapshot(survivor), survivor.EncryptedText));
        var outbox = await database.OutboxMessages.AsNoTracking().SingleAsync(value => value.Id == pending.Id, Ct);
        Assert.Equal(OutboxStatus.Pending, outbox.Status); Assert.Equal("keep-encrypted-delivery", outbox.EncryptedPayload);
    }
    [Fact]
    public async Task Installed_off_maintenance_runs_at_startup_and_again_after_one_day_without_transport_secrets()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(WhatsAppPrivacyFixture.NowUtc));
        await using var setup = WhatsAppPrivacyFixture.Host(factory, clock);
        var old = Message(91, true); var almost = Message(89, true);
        await WhatsAppPrivacyFixture.TransactionAsync(setup.Services, (services, _) =>
        { services.GetRequiredService<ApplicationDbContext>().AddRange(old, almost); return Task.CompletedTask; }, Ct);
        await using var running = WhatsAppPrivacyFixture.Host(factory, clock);
        Assert.False(running.Services.GetRequiredService<IWhatsAppAvailability>().IsEnabled);
        var dispatcher = running.Services.GetRequiredService<ScheduledJobDispatcher>();
        await dispatcher.RunAsync(RetentionJob.Id, Ct);
        await WaitUntilDeletedAsync(running.Services, old.Id);
        clock.Advance(TimeSpan.FromDays(1));
        await dispatcher.RunAsync(RetentionJob.Id, Ct);
        await WaitUntilDeletedAsync(running.Services, almost.Id);
    }
    [Fact]
    public async Task The_purge_physically_deletes_expired_media_with_profile_name_and_keeps_recent()
    {
        await using var host = WhatsAppPrivacyFixture.Host(factory);
        var expired = MediaWithProfile(91); var recent = MediaWithProfile(89);
        await WhatsAppPrivacyFixture.TransactionAsync(host.Services, (services, _) =>
        { services.GetRequiredService<ApplicationDbContext>().AddRange(expired, recent); return Task.CompletedTask; }, Ct);
        var worker = new RetentionJob(host.Services.GetRequiredService<IServiceScopeFactory>(),
            host.Services.GetRequiredService<ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs.TenantJobRunner>(),
            NullLogger<RetentionJob>.Instance);
        Assert.True(await worker.RunOnceAsync(Ct) >= 1);
        await using var read = host.Services.CreateAsyncScope();
        var rows = await read.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<WhatsAppMessage>().AsNoTracking()
            .Where(value => value.Id == expired.Id || value.Id == recent.Id).ToDictionaryAsync(value => value.Id, Ct);
        Assert.False(rows.ContainsKey(expired.Id));
        Assert.Equal(("image", "encrypted-profile-name", Snapshot(recent)),
            (rows[recent.Id].ContentType, rows[recent.Id].EncryptedProfileName, Snapshot(rows[recent.Id])));
    }

    [Fact]
    public async Task Physical_purge_at_90_days_consolidates_delivery_status_before_deleting()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(WhatsAppPrivacyFixture.NowUtc));
        // Base propia: el número de Plataforma que conecta encendería WhatsApp en los demás tests de la clase, que lo esperan apagado.
        await using var isolated = new ApiFactory();
        await isolated.InitializeAsync();
        await using var host = WhatsAppPrivacyFixture.Host(isolated, clock);
        await host.Services.SeedDatabaseAsync(Ct);
        var email = Email.Create("due-wa-90-" + Guid.NewGuid().ToString("N")[..6] + "@example.test").Value;
        Guid userId = Guid.Empty;
        await WhatsAppPrivacyFixture.TransactionAsync(host.Services, async (services, ct) =>
        {
            userId = (await services.GetRequiredService<IUserRepository>().CreateAsync("Dueña 90d", "es-AR",
                "America/Argentina/Buenos_Aires", ct)).Id;
        }, Ct);
        var owner = new AccountJourney(userId, email);
        var organizationId = await OrganizationJourney.StageAsync(isolated, owner, "WA90 Retention", Ct);
        var oldAtUtc = WhatsAppPrivacyFixture.NowUtc.AddDays(-91);
        var orgOutboxId = Guid.NewGuid();
        var broadcastOutboxId = Guid.NewGuid();
        var platformOutboxId = Guid.NewGuid();
        Guid orgChatMsgId = Guid.Empty;
        Guid broadcastRecipientId = Guid.Empty;
        Guid platformChatMsgId = Guid.Empty;

        var orgChannel = WhatsAppChannel.Connect(organizationId, null, "pn-90-org", "waba-90-org",
            PhoneNumber.Create("+5491130000001").Value, "Org 90", false, true, WhatsAppChannelSource.Signup,
            "America/Argentina/Buenos_Aires", oldAtUtc);
        var platformChannel = WhatsAppChannel.Connect(null, null, "pn-90-plat", "waba-90-plat",
            PhoneNumber.Create("+5491130000002").Value, "Platform 90", false, true, WhatsAppChannelSource.Configuration,
            WhatsAppChannel.PlatformUsageTimeZoneId, oldAtUtc);

        var platformAccepted = WhatsAppMessage.Create(platformChannel.PhoneNumberId, "wamid-90-plat", "accepted",
            WhatsAppMessageDirection.Outbound, WhatsAppMessageKind.Text, WhatsAppMessageStatus.Delivered,
            oldAtUtc, oldAtUtc, outboxMessageId: platformOutboxId, channelId: platformChannel.Id);
        var orgAccepted = WhatsAppMessage.Create(orgChannel.PhoneNumberId, "wamid-90-org", "accepted",
            WhatsAppMessageDirection.Outbound, WhatsAppMessageKind.Text, WhatsAppMessageStatus.Read,
            oldAtUtc, oldAtUtc, outboxMessageId: orgOutboxId, channelId: orgChannel.Id);
        var broadcastAccepted = WhatsAppMessage.Create(orgChannel.PhoneNumberId, "wamid-90-bcast", "accepted",
            WhatsAppMessageDirection.Outbound, WhatsAppMessageKind.Template, WhatsAppMessageStatus.Delivered,
            oldAtUtc, oldAtUtc, outboxMessageId: broadcastOutboxId, channelId: orgChannel.Id);

        var platChat = PlatformWhatsAppChat.Create(platformChannel.Id, PhoneNumber.Create("+5491140000001").Value, oldAtUtc);
        var platMsg = PlatformWhatsAppChatMessage.Outbound(platChat.Id, WhatsAppChatMessageKind.Text, owner.UserId,
            "Operador", "Respuesta", platformOutboxId, null, oldAtUtc);
        platformChatMsgId = platMsg.Id;

        await WhatsAppPrivacyFixture.TransactionAsync(host.Services, (services, _) =>
        {
            var db = services.GetRequiredService<ApplicationDbContext>();
            var events = services.GetRequiredService<ISecurityEventRepository>();
            events.Add(SecurityEvent.ForPlatformSettings(AuditActorKind.System, Guid.Empty, "Test platform channel", oldAtUtc));
            events.Add(SecurityEvent.ForTenantFeatures(AuditActorKind.System, Guid.Empty, organizationId, "Test org channel", oldAtUtc));
            db.AddRange(orgChannel, platformChannel, platformAccepted, orgAccepted, broadcastAccepted, platChat, platMsg);
            return Task.CompletedTask;
        }, Ct);

        await using (var scope = host.Services.CreateAsyncScope())
        {
            using var tenantScope = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(organizationId);
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(ct =>
            {
                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var phone = PhoneNumber.Create("+5491140000002").Value;
                var customer = WhatsAppCustomer.Create(phone, oldAtUtc);
                var orgChat = WhatsAppChat.ForCustomer(orgChannel.Id, phone, customer.Id, oldAtUtc);
                var orgMsg = WhatsAppChatMessage.Outbound(orgChat.Id, WhatsAppChatMessageKind.Text, owner.UserId,
                    "Asesor", "Hola", orgOutboxId, null, oldAtUtc);
                orgChatMsgId = orgMsg.Id;
                var broadcast = WhatsAppBroadcast.Create("Difusión 90d", Guid.NewGuid(), "Plantilla", [],
                    WhatsAppAudienceKind.AllAccepting, null, null, 1, new Money(0.1m, CurrencyCode.Create("USD").Value));
                var recipient = WhatsAppBroadcastRecipient.Create(broadcast.Id, customer.Id, phone, oldAtUtc);
                recipient.MarkSent(broadcastOutboxId, oldAtUtc);
                broadcastRecipientId = recipient.Id;
                db.AddRange(customer, orgChat, orgMsg, broadcast, recipient);
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, Ct);
        }

        var worker = new RetentionJob(host.Services.GetRequiredService<IServiceScopeFactory>(),
            host.Services.GetRequiredService<ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs.TenantJobRunner>(),
            NullLogger<RetentionJob>.Instance);
        Assert.True(await worker.RunOnceAsync(Ct) >= 3);

        await using var verify = host.Services.CreateAsyncScope();
        var readDb = verify.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var remaining = await readDb.Set<WhatsAppMessage>().AsNoTracking()
            .Where(row => row.Id == platformAccepted.Id || row.Id == orgAccepted.Id || row.Id == broadcastAccepted.Id)
            .CountAsync(Ct);
        Assert.Equal(0, remaining);
        var savedPlat = await readDb.Set<PlatformWhatsAppChatMessage>().AsNoTracking().SingleAsync(m => m.Id == platformChatMsgId, Ct);
        Assert.Equal(WhatsAppChatMessageStatus.Delivered, savedPlat.Status);

        using var verifyTenant = verify.ServiceProvider.GetRequiredService<ITenantScope>().Enter(organizationId);
        var savedOrg = await readDb.Set<WhatsAppChatMessage>().AsNoTracking().SingleAsync(m => m.Id == orgChatMsgId, Ct);
        var savedRecipient = await readDb.Set<WhatsAppBroadcastRecipient>().AsNoTracking().SingleAsync(r => r.Id == broadcastRecipientId, Ct);
        Assert.Equal((WhatsAppChatMessageStatus.Read, "wamid-90-org"), (savedOrg.Status, savedOrg.Wamid));
        Assert.Equal(WhatsAppRecipientStatus.Delivered, savedRecipient.Status);
    }

    [Fact]
    public async Task At_90_days_an_organization_that_cannot_consolidate_retains_only_its_messages_and_the_rest_are_deleted()
    {
        var gate = new ConsolidationGate();
        await using var host = WhatsAppPrivacyFixture.Host(factory).WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            var original = services.Last(descriptor => descriptor.ServiceType == typeof(IWhatsAppMessageRetentionService));
            services.Remove(original);
            services.AddScoped<IWhatsAppMessageRetentionService>(provider => new GatedRetentionService(
                (IWhatsAppMessageRetentionService)ActivatorUtilities.CreateInstance(provider, original.ImplementationType!),
                provider.GetRequiredService<ITenantContext>(), gate));
        }));
        Guid userId = Guid.Empty;
        await WhatsAppPrivacyFixture.TransactionAsync(host.Services, async (services, ct) =>
        {
            userId = (await services.GetRequiredService<IUserRepository>().CreateAsync("Dueña 90d", "es-AR",
                "America/Argentina/Buenos_Aires", ct)).Id;
        }, Ct);
        var owner = new AccountJourney(userId, Email.Create("wa90-gate-" + Guid.NewGuid().ToString("N")[..6] + "@example.test").Value);
        gate.FailingOrganizationId = await OrganizationJourney.StageAsync(factory, owner, "WA90 Falla", Ct);
        var workingOrganizationId = await OrganizationJourney.StageAsync(factory, owner, "WA90 Sigue", Ct);
        var oldAtUtc = WhatsAppPrivacyFixture.NowUtc.AddDays(-91);
        var failingChannel = OrganizationChannel(gate.FailingOrganizationId, oldAtUtc);
        var workingChannel = OrganizationChannel(workingOrganizationId, oldAtUtc);

        // Lo de la organización que falla es lo más viejo y llena el primer lote entero, y algo más.
        WhatsAppMessage[] failing = [.. Enumerable.Range(0, 105).Select(_ => Accepted(failingChannel.PhoneNumberId, oldAtUtc.AddDays(-5)))];
        WhatsAppMessage[] others =
        [
            .. Enumerable.Range(0, 3).Select(_ => Accepted(workingChannel.PhoneNumberId, oldAtUtc)),
            Message(91, true),
            Message(91, true),
        ];
        await WhatsAppPrivacyFixture.TransactionAsync(host.Services, (services, _) =>
        {
            var events = services.GetRequiredService<ISecurityEventRepository>();
            events.Add(SecurityEvent.ForTenantFeatures(AuditActorKind.System, Guid.Empty, gate.FailingOrganizationId, "Test org channel", oldAtUtc));
            events.Add(SecurityEvent.ForTenantFeatures(AuditActorKind.System, Guid.Empty, workingOrganizationId, "Test org channel", oldAtUtc));
            var db = services.GetRequiredService<ApplicationDbContext>();
            db.AddRange(failingChannel, workingChannel);
            db.AddRange(failing);
            db.AddRange(others);
            return Task.CompletedTask;
        }, Ct);

        using var logs = new CapturedLogs();
        using var factoryLogs = LoggerFactory.Create(builder => builder.AddProvider(logs));
        var worker = new RetentionJob(host.Services.GetRequiredService<IServiceScopeFactory>(),
            host.Services.GetRequiredService<ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs.TenantJobRunner>(),
            factoryLogs.CreateLogger<RetentionJob>());
        var result = await worker.RunAsync(Ct);

        Assert.Equal(JobRunOutcome.Partial, result.Outcome);
        Assert.Equal(JobRunReason.ScopesFailed, result.Reason);
        Assert.Equal(1, result.FailedScopes);
        Assert.True(result.HasPendingWork);
        Assert.Contains(logs.Records, entry => entry.Level == LogLevel.Warning
            && entry.Text.Contains("WhatsApp retention partial", StringComparison.Ordinal));
        Guid[] failingIds = [.. failing.Select(row => row.Id)];
        Guid[] otherIds = [.. others.Select(row => row.Id)];
        Assert.Equal((failing.Length, 0), (await CountAsync(host.Services, failingIds), await CountAsync(host.Services, otherIds)));
        // Una organización que falló no se reintenta en la misma vuelta: el segundo lote retiene lo suyo sin volver a probar.
        Assert.Equal(1, gate.FailedAttempts);

        // Cuando vuelve a poder consolidar, la vuelta siguiente borra lo que había retenido.
        gate.FailingOrganizationId = Guid.Empty;
        await worker.RunOnceAsync(Ct);
        Assert.Equal(0, await CountAsync(host.Services, failingIds));
    }

    [Fact]
    public async Task At_90_days_only_finished_rows_are_deleted_and_pending_or_exhausted_work_keeps_its_content()
    {
        await using var host = WhatsAppPrivacyFixture.Host(factory);
        var nowUtc = WhatsAppPrivacyFixture.NowUtc;
        var pending = Queued(91);
        pending.RecordMedia("pending-media", "image/jpeg", "digest", "encrypted-name");
        var postponed = Queued(91);
        var postponedLease = Guid.NewGuid();
        Assert.True(postponed.TryLease(postponedLease, nowUtc, TimeSpan.FromMinutes(1)));
        Assert.True(postponed.Postpone(postponedLease, nowUtc, TimeSpan.FromHours(1)));
        var leased = Queued(91);
        Assert.True(leased.TryLease(Guid.NewGuid(), nowUtc, TimeSpan.FromHours(1)));
        var retrying = Queued(91);
        var retryingLease = Guid.NewGuid();
        Assert.True(retrying.TryLease(retryingLease, nowUtc, TimeSpan.FromMinutes(1)));
        Assert.True(retrying.Fail(retryingLease, nowUtc, TimeSpan.FromMinutes(1), maxAttempts: 8));
        var exhausted = Queued(91);
        var exhaustedLease = Guid.NewGuid();
        Assert.True(exhausted.TryLease(exhaustedLease, nowUtc, TimeSpan.FromMinutes(1)));
        Assert.True(exhausted.Fail(exhaustedLease, nowUtc, TimeSpan.FromMinutes(1), maxAttempts: 1));
        var processed = Message(91, true);
        WhatsAppMessage[] queued = [pending, postponed, leased, retrying, exhausted];
        await WhatsAppPrivacyFixture.TransactionAsync(host.Services, (services, _) =>
        {
            services.GetRequiredService<ApplicationDbContext>().AddRange([.. queued, processed]);
            return Task.CompletedTask;
        }, Ct);
        var expected = queued.ToDictionary(row => row.Id, Snapshot);

        using var logs = new CapturedLogs();
        using var factoryLogs = LoggerFactory.Create(builder => builder.AddProvider(logs));
        var worker = new RetentionJob(host.Services.GetRequiredService<IServiceScopeFactory>(),
            host.Services.GetRequiredService<ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs.TenantJobRunner>(),
            factoryLogs.CreateLogger<RetentionJob>());
        var result = await worker.RunAsync(Ct);

        Assert.Equal(JobRunOutcome.Partial, result.Outcome);
        Assert.True(result.HasPendingWork);
        Assert.Null(result.Reason);
        Assert.Contains(logs.Records, entry => entry.Level == LogLevel.Warning
            && entry.Text.Contains("protected True", StringComparison.Ordinal));
        // Sin una resolución de la incidencia tampoco se puede borrar la entrada agotada.
        Assert.Equal(0, await CountAsync(host.Services, [processed.Id]));
        await using var read = host.Services.CreateAsyncScope();
        Guid[] queuedIds = [.. queued.Select(row => row.Id)];
        var rows = await read.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<WhatsAppMessage>().AsNoTracking()
            .Where(row => queuedIds.Contains(row.Id)).ToArrayAsync(Ct);
        Assert.Equal(expected.OrderBy(pair => pair.Key).Select(pair => (pair.Value, (string?)"encrypted-human-text")),
            rows.OrderBy(row => row.Id).Select(row => (Snapshot(row), row.EncryptedText)));
    }

    [Fact]
    public async Task A_batch_that_another_transaction_holds_whole_does_not_end_the_purge_and_the_next_run_retries_it()
    {
        await using var host = WhatsAppPrivacyFixture.Host(factory);
        // Lo más viejo llena un lote entero (100) y lo tiene tomado otra transacción; lo que sigue está libre.
        WhatsAppMessage[] held = [.. Enumerable.Range(0, 100).Select(_ => Message(400, false))];
        WhatsAppMessage[] free = [Message(91, false), Message(91, true)];
        await WhatsAppPrivacyFixture.TransactionAsync(host.Services, (services, _) =>
        {
            services.GetRequiredService<ApplicationDbContext>().AddRange([.. held, .. free]);
            return Task.CompletedTask;
        }, Ct);
        Guid[] heldIds = [.. held.Select(row => row.Id)];
        Guid[] freeIds = [.. free.Select(row => row.Id)];
        var worker = new RetentionJob(host.Services.GetRequiredService<IServiceScopeFactory>(),
            host.Services.GetRequiredService<ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs.TenantJobRunner>(),
            NullLogger<RetentionJob>.Instance);

        await using (var lockConnection = new NpgsqlConnection(factory.ConnectionString))
        {
            await lockConnection.OpenAsync(Ct);
            await using var lockTransaction = await lockConnection.BeginTransactionAsync(Ct);
            await using (var lockRows = new NpgsqlCommand("""
                SELECT count(*) FROM (SELECT "Id" FROM identity."WhatsAppMessages" WHERE "Id" = ANY(@ids) FOR UPDATE) AS held
                """, lockConnection, lockTransaction))
            {
                lockRows.Parameters.AddWithValue("ids", heldIds);
                Assert.Equal((long)held.Length, await lockRows.ExecuteScalarAsync(Ct));
            }

            var result = await worker.RunAsync(Ct).WaitAsync(TimeSpan.FromSeconds(30), Ct);
            Assert.Equal(JobRunOutcome.Partial, result.Outcome);
            Assert.True(result.HasPendingWork);
            Assert.Null(result.Reason);
            Assert.Equal((held.Length, 0), (await CountAsync(host.Services, heldIds), await CountAsync(host.Services, freeIds)));
            await lockTransaction.RollbackAsync(Ct);
        }

        // La exclusión dura solo esa vuelta: la siguiente toma lo que había quedado.
        await worker.RunOnceAsync(Ct);
        Assert.Equal(0, await CountAsync(host.Services, heldIds));
    }

    [Fact]
    public async Task A_batch_that_fails_does_not_block_a_subsequent_retry_run_via_dispatcher()
    {
        var gate = new ConsolidationGate { FailingPlans = 1 };
        await using var host = WhatsAppPrivacyFixture.Host(factory).WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            var original = services.Last(descriptor => descriptor.ServiceType == typeof(IWhatsAppMessageRetentionService));
            services.Remove(original);
            services.AddScoped<IWhatsAppMessageRetentionService>(provider => new GatedRetentionService(
                (IWhatsAppMessageRetentionService)ActivatorUtilities.CreateInstance(provider, original.ImplementationType!),
                provider.GetRequiredService<ITenantContext>(), gate));
        }));
        var expired = Message(91, true);
        await WhatsAppPrivacyFixture.TransactionAsync(host.Services, (services, _) =>
        {
            services.GetRequiredService<ApplicationDbContext>().Add(expired);
            return Task.CompletedTask;
        }, Ct);

        var dispatcher = host.Services.GetRequiredService<ScheduledJobDispatcher>();
        var failure = await Assert.ThrowsAsync<ScheduledJobFailedException>(() => dispatcher.RunAsync(RetentionJob.Id, Ct));
        Assert.Equal(nameof(JobRunReason.ScopesFailed), failure.ExceptionType);
        Assert.Equal(0, gate.FailingPlans);
        Assert.Equal(1, await CountAsync(host.Services, [expired.Id]));

        await dispatcher.RunAsync(RetentionJob.Id, Ct);
        Assert.Equal(0, await CountAsync(host.Services, [expired.Id]));
    }

    private static async Task<int> CountAsync(IServiceProvider services, Guid[] ids)
    {
        await using var scope = services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<WhatsAppMessage>().AsNoTracking()
            .CountAsync(row => ids.Contains(row.Id), Ct);
    }

    private static WhatsAppChannel OrganizationChannel(Guid organizationId, DateTime connectedAtUtc)
    {
        var phoneNumberId = WhatsAppAttentionJourney.NewNumberId();
        return WhatsAppChannel.Connect(organizationId, null, phoneNumberId, "waba-" + phoneNumberId,
            PhoneNumber.Create(WhatsAppAttentionJourney.NewPhone()).Value, "Org 90", false, true, WhatsAppChannelSource.Signup,
            "America/Argentina/Buenos_Aires", connectedAtUtc);
    }

    private static WhatsAppMessage Accepted(string phoneNumberId, DateTime receivedAtUtc) => WhatsAppMessage.Create(phoneNumberId,
        "wamid.90." + Guid.NewGuid().ToString("N"), "accepted", WhatsAppMessageDirection.Outbound, WhatsAppMessageKind.Text,
        WhatsAppMessageStatus.Delivered, receivedAtUtc, receivedAtUtc, outboxMessageId: Guid.NewGuid());

    private sealed class ConsolidationGate
    {
        public Guid FailingOrganizationId { get; set; }
        public int FailedAttempts { get; set; }
        public int FailingPlans { get; set; }
    }

    /// <summary>
    /// La retención de siempre, salvo que la organización del alcance no puede consolidar, y que los primeros planes devuelven una
    /// falla (por ejemplo, la base no respondió).
    /// </summary>
    private sealed class GatedRetentionService(IWhatsAppMessageRetentionService inner, ITenantContext tenant, ConsolidationGate gate)
        : IWhatsAppMessageRetentionService
    {
        public Task<Result<WhatsAppExpiredMessagesPlan>> PlanExpiredMessagesAsync(IReadOnlyCollection<Guid> excludedIds, CancellationToken ct)
        {
            if (gate.FailingPlans <= 0) return inner.PlanExpiredMessagesAsync(excludedIds, ct);
            gate.FailingPlans--;
            return Task.FromResult(Result.Failure<WhatsAppExpiredMessagesPlan>(
                Error.Failure("Test.WhatsAppRetention.Unavailable", "Simulated failure.")));
        }

        public Task<Result> ConsolidateOrganizationMessagesAsync(IReadOnlyCollection<Guid> outboxMessageIds, CancellationToken ct)
        {
            if (tenant.TenantId != gate.FailingOrganizationId) return inner.ConsolidateOrganizationMessagesAsync(outboxMessageIds, ct);
            gate.FailedAttempts++;
            throw new InvalidOperationException("Simulated organization consolidation failure.");
        }

        public Task<Result<IReadOnlyList<Guid>>> PurgeExpiredMessagesAsync(IReadOnlyCollection<Guid> candidateIds, CancellationToken ct) =>
            inner.PurgeExpiredMessagesAsync(candidateIds, ct);

        public Task<Result<int>> ClearExpiredTextsAsync(CancellationToken ct) => inner.ClearExpiredTextsAsync(ct);

        public Task<Result<int>> PurgeExpiredQuotaIpsAsync(CancellationToken ct) => inner.PurgeExpiredQuotaIpsAsync(ct);

        public Task<Result<int>> ClearExpiredOrganizationChatsAsync(CancellationToken ct, WhatsAppPrefillProgress? progress = null) => inner.ClearExpiredOrganizationChatsAsync(ct, progress);

        public Task<Result<int>> ClearExpiredPlatformChatsAsync(CancellationToken ct) => inner.ClearExpiredPlatformChatsAsync(ct);
    }

    /// <summary>Una foto sin texto: lo único personal que guarda es el nombre del perfil (C14 de la E12). Ya la procesó la cola.</summary>
    private static WhatsAppMessage MediaWithProfile(int age) => Processed(WhatsAppMessage.Create("retention-number", Guid.NewGuid().ToString("N"), "inbound",
        WhatsAppMessageDirection.Inbound, WhatsAppMessageKind.Unsupported, WhatsAppMessageStatus.Pending, WhatsAppPrivacyFixture.NowUtc,
        WhatsAppPrivacyFixture.NowUtc.AddDays(-age), contentType: "image", encryptedProfileName: "encrypted-profile-name"));
    /// <summary>Una entrada que la cola ya procesó, o una aceptación, que no pasa por la cola.</summary>
    private static WhatsAppMessage Message(int age, bool inbound) => Processed(Queued(age, inbound));
    private static WhatsAppMessage Queued(int age, bool inbound = true) => WhatsAppMessage.Create("retention-number", Guid.NewGuid().ToString("N"), inbound ? "inbound" : "accepted",
        inbound ? WhatsAppMessageDirection.Inbound : WhatsAppMessageDirection.Outbound, WhatsAppMessageKind.Text, WhatsAppMessageStatus.Pending,
        WhatsAppPrivacyFixture.NowUtc.AddYears(10), WhatsAppPrivacyFixture.NowUtc.AddDays(-age), encryptedText: "encrypted-human-text");
    private static WhatsAppMessage Processed(WhatsAppMessage message)
    {
        if (!message.IsQueuedInbound) return message;
        var lease = Guid.NewGuid();
        Assert.True(message.TryLease(lease, message.ReceivedAtUtc, TimeSpan.FromMinutes(1)));
        Assert.True(message.Complete(lease, message.ReceivedAtUtc));
        return message;
    }
    private static string Snapshot(WhatsAppMessage row) => string.Join('|', row.Id, row.Wamid, row.PhoneNumberId, row.EventType, row.Direction, row.Kind, row.Status,
        row.ReceivedAtUtc.Ticks, row.OccurredAtUtc.Ticks, row.ProcessedAtUtc, row.Attempts, row.LeaseId, row.LeaseUntilUtc, row.NextAttemptAtUtc,
        row.ContactId, row.OriginalUserId, row.OriginalMethodId, row.OutboxMessageId, row.ReplyId, row.MediaId, row.EncryptedFileName);
    private static async Task WaitUntilDeletedAsync(IServiceProvider services, Guid id)
    {
        for (var attempt = 0; attempt < 200; attempt++)
        {
            await using var scope = services.CreateAsyncScope();
            if (await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<WhatsAppMessage>().AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, Ct) is null) return;
            await Task.Delay(25, Ct);
        }
        Assert.Fail("The installed privacy worker did not delete the expired message.");
    }
}

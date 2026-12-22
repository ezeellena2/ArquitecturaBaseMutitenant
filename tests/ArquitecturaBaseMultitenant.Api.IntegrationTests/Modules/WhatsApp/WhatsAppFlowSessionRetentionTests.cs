using System.Security.Cryptography;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Legal;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Legal;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using RetentionJob = ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Retention.WhatsAppMessageRetentionJob;
using Microsoft.Extensions.Time.Testing;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>
/// E14 (B11, §3, §6.9 y §10): limpieza por lotes (<c>FOR UPDATE SKIP LOCKED</c>) de ofertas vencidas o procesadas en
/// <c>WhatsAppFlowSessions</c>, también con dos corridas a la vez; retención de 90 días que vacía <c>ProtectedFlowResponse</c> en un
/// <c>nfm_reply</c> procesado sin texto conservando uno sin procesar; y baja de cuenta en la organización que olvida <c>SentByUserId</c>
/// y <c>RecipientUserId</c>.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class WhatsAppFlowSessionRetentionTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task VerifyPrefillCursorAsync(IServiceProvider services, Guid organizationId)
    {
        await using var connection = new NpgsqlConnection(factory.AdminConnectionString);
        await connection.OpenAsync(Ct);
        await using var locks = await connection.BeginTransactionAsync(Ct);
        await SetTenantRlsAsync(connection, locks, organizationId);
        await using var command = new NpgsqlCommand("""
            SELECT "Id" FROM tenant."WhatsAppFlowSessions" WHERE "TenantId" = @tenant AND "ProtectedPrefill" IS NOT NULL
            ORDER BY "SentAtUtc", "Id" LIMIT 100 FOR UPDATE
            """, connection, locks);
        command.Parameters.AddWithValue("tenant", organizationId);
        Assert.NotNull(await command.ExecuteScalarAsync(Ct));
        using var logs = new CapturedLogs();
        using var logFactory = LoggerFactory.Create(builder => builder.AddProvider(logs));
        var job = new RetentionJob(services.GetRequiredService<IServiceScopeFactory>(), services.GetRequiredService<TenantJobRunner>(),
            logFactory.CreateLogger<RetentionJob>());
        await using var scope = services.CreateAsyncScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(organizationId);
        Assert.Equal(1, await job.PurgeOrganizationAsync(scope.ServiceProvider, Ct));
        Assert.Contains(logs.Records, entry => entry.Level == LogLevel.Warning && entry.Text.Contains("WhatsApp retention partial", StringComparison.Ordinal));
        await locks.CommitAsync(Ct);
        Assert.Equal(100, await job.PurgeOrganizationAsync(scope.ServiceProvider, Ct));
    }

    [Fact]
    public async Task Expired_and_processed_flow_session_offers_are_cleared_in_batches_with_two_concurrent_runs()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2044, 6, 15, 14, 0, 0, TimeSpan.Zero));
        await using var host = WhatsAppPrivacyFixture.Host(factory, clock);

        Guid ownerId = Guid.Empty;
        await WhatsAppPrivacyFixture.TransactionAsync(host.Services, async (services, ct) =>
        {
            ownerId = (await services.GetRequiredService<IUserRepository>()
                .CreateAsync("Dueña ofertas", "es-AR", "America/Argentina/Buenos_Aires", ct)).Id;
        }, Ct);

        var owner = new AccountJourney(ownerId, Email.Create("wa-offer-" + Guid.NewGuid().ToString("N")[..6] + "@example.test").Value);
        var organizationId = await OrganizationJourney.StageAsync(factory, owner, "WA Ofertas Vencidas", Ct);
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var sentAtUtc = nowUtc.AddHours(-26);
        var expiredAtUtc = nowUtc.AddHours(-2);

        var channelPhoneId = WhatsAppAttentionJourney.NewNumberId();
        var channel = WhatsAppChannel.Connect(
            organizationId,
            null,
            channelPhoneId,
            "waba-" + channelPhoneId,
            PhoneNumber.Create(WhatsAppAttentionJourney.NewPhone()).Value,
            "Org Ofertas",
            false,
            true,
            WhatsAppChannelSource.Signup,
            "America/Argentina/Buenos_Aires",
            sentAtUtc);

        await WhatsAppPrivacyFixture.TransactionAsync(host.Services, (services, _) =>
        {
            services.GetRequiredService<ISecurityEventRepository>().Add(
                SecurityEvent.ForTenantFeatures(AuditActorKind.System, Guid.Empty, organizationId, "Test channel", sentAtUtc));
            services.GetRequiredService<ApplicationDbContext>().Add(channel);
            return Task.CompletedTask;
        }, Ct);

        Guid lockedExpiredId = Guid.Empty;
        Guid processedSessionId = Guid.Empty;
        Guid activeSessionId = Guid.Empty;
        Guid inFlightSessionId = Guid.Empty;
        var expiredIds = new List<Guid>(105);

        await using (var scope = host.Services.CreateAsyncScope())
        {
            using var tenantScope = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(organizationId);
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(ct =>
            {
                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var phone = PhoneNumber.Create(WhatsAppAttentionJourney.NewPhone()).Value;
                var customer = WhatsAppCustomer.Create(phone, sentAtUtc);
                var chat = WhatsAppChat.ForCustomer(channel.Id, phone, customer.Id, sentAtUtc);
                var binding = WhatsAppFlowBinding.Create(
                    Guid.NewGuid(),
                    Guid.NewGuid(),
                    channel.WabaId,
                    "Visita a cliente · v1 · ab63a1f9",
                    WhatsAppFlowLimits.Profile,
                    NewHex64(),
                    "[]",
                    sentAtUtc);

                var offerHash = NewHex64();
                var expiredSessions = Enumerable.Range(0, 105)
                    .Select(index => WhatsAppFlowSession.CreateForCustomer(
                        chat.Id,
                        customer.Id,
                        ownerId,
                        binding.VersionId,
                        1,
                        binding.Id,
                        "Visita a cliente",
                        "es-AR",
                        NewHex64(),
                        sentAtUtc,
                        expiredAtUtc.AddSeconds(index),
                        "enc:expired-offer-" + index,
                        offerHash))
                    .ToArray();
                lockedExpiredId = expiredSessions[0].Id;
                // Esta sesión no tiene catálogos. Cuando salga el resto del lote, sólo la ubicación debe descubrir la organización.
                expiredSessions[0].ClearOffer();
                expiredSessions[0].RequestLocation("enc:location-flow");
                expiredSessions[0].ResolveLocation("enc:expired-point");
                expiredIds.AddRange(expiredSessions.Select(row => row.Id));

                var processed = WhatsAppFlowSession.CreateForCustomer(
                    chat.Id,
                    customer.Id,
                    ownerId,
                    binding.VersionId,
                    1,
                    binding.Id,
                    "Visita a cliente",
                    "es-AR",
                    NewHex64(),
                    nowUtc.AddMinutes(-10),
                    nowUtc.AddHours(20),
                    "enc:processed-offer",
                    offerHash);
                processed.Complete(Guid.NewGuid(), Guid.NewGuid(), "VIS-000001");
                processedSessionId = processed.Id;

                var active = WhatsAppFlowSession.CreateForCustomer(
                    chat.Id,
                    customer.Id,
                    ownerId,
                    binding.VersionId,
                    1,
                    binding.Id,
                    "Visita a cliente",
                    "es-AR",
                    NewHex64(),
                    nowUtc.AddMinutes(-10),
                    nowUtc.AddHours(20),
                    "enc:active-offer",
                    offerHash);
                activeSessionId = active.Id;

                var inFlight = WhatsAppFlowSession.CreateForCustomer(
                    chat.Id,
                    customer.Id,
                    ownerId,
                    binding.VersionId,
                    1,
                    binding.Id,
                    "Visita a cliente",
                    "es-AR",
                    NewHex64(),
                    nowUtc.AddHours(-3),
                    nowUtc.AddHours(-1),
                    "enc:inflight-offer",
                    offerHash);
                var contact = WhatsAppContact.Create(phone, sentAtUtc);
                var arrival = nowUtc.AddMinutes(-75);
                var inbound = FlowReply(channel, contact, arrival, arrival);
                var reply = WhatsAppChatMessage.InboundForm(chat.Id, inbound.Wamid, inFlight.Id, arrival);
                inFlight.AttachResponse(reply.Id);
                db.AddRange(contact, inbound, reply);
                inFlightSessionId = inFlight.Id;

                db.AddRange(customer, chat, binding, processed, active, inFlight);
                db.AddRange(expiredSessions);
                foreach (var index in Enumerable.Range(0, 101))
                {
                    var sent = nowUtc.AddDays(-100).AddSeconds(index);
                    var closed = WhatsAppFlowSession.CreateForCustomer(chat.Id, customer.Id, ownerId, binding.VersionId,
                        1, binding.Id, "Visita", "es-AR", NewHex64(), sent, sent.AddHours(24), "enc:offer", offerHash);
                    closed.SetProtectedPrefill("enc:prefill");
                    closed.Complete(Guid.NewGuid(), Guid.NewGuid(), $"VIS-{index + 100}");
                    db.Add(closed);
                }
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, Ct);
        }

        // Simulamos una sesión procesada que hubiese conservado ProtectedOffer en la base para comprobar también esa rama.
        await using (var prepConn = new NpgsqlConnection(factory.AdminConnectionString))
        {
            await prepConn.OpenAsync(Ct);
            await using var prepTx = await prepConn.BeginTransactionAsync(Ct);
            await SetTenantRlsAsync(prepConn, prepTx, organizationId);
            await using var prepCmd = new NpgsqlCommand(
                """UPDATE tenant."WhatsAppFlowSessions" SET "ProtectedOffer" = 'enc:leftover-processed' WHERE "Id" = @id""",
                prepConn,
                prepTx);
            prepCmd.Parameters.AddWithValue("id", processedSessionId);
            Assert.Equal(1, await prepCmd.ExecuteNonQueryAsync(Ct));
            await prepTx.CommitAsync(Ct);
        }

        await VerifyPrefillCursorAsync(host.Services, organizationId);
        var first = CreateCleanupJob(host.Services);
        var second = CreateCleanupJob(host.Services);

        // Dos corridas simultáneas mientras otra transacción retiene el lock de una fila vencida (SKIP LOCKED).
        await using (var lockConnection = new NpgsqlConnection(factory.AdminConnectionString))
        {
            await lockConnection.OpenAsync(Ct);
            await using var lockTransaction = await lockConnection.BeginTransactionAsync(Ct);
            await SetTenantRlsAsync(lockConnection, lockTransaction, organizationId);
            await using (var lockCmd = new NpgsqlCommand(
                """SELECT "Id" FROM tenant."WhatsAppFlowSessions" WHERE "Id" = @id FOR UPDATE""",
                lockConnection,
                lockTransaction))
            {
                lockCmd.Parameters.AddWithValue("id", lockedExpiredId);
                Assert.Equal(lockedExpiredId, await lockCmd.ExecuteScalarAsync(Ct));
            }

            var counts = await Task.WhenAll(first.RunOnceAsync(Ct), second.RunOnceAsync(Ct))
                .WaitAsync(TimeSpan.FromSeconds(30), Ct);
            Assert.True(counts[0] + counts[1] >= 105);

            var duringLock = await ReadOffersAsync(host.Services, organizationId,
                [.. expiredIds, processedSessionId, activeSessionId, inFlightSessionId]);
            Assert.NotNull(duringLock[lockedExpiredId]);
            Assert.All(expiredIds.Skip(1), id => Assert.Null(duringLock[id]));
            Assert.Null(duringLock[processedSessionId]);
            Assert.Equal("enc:active-offer", duringLock[activeSessionId]);
            Assert.Equal("enc:inflight-offer", duringLock[inFlightSessionId]);

            await lockTransaction.RollbackAsync(Ct);
        }

        // Liberado el lock, dos corridas simultáneas compiten por la fila que faltaba (SKIP LOCKED): exactamente una la limpia.
        var unlockedCounts = await Task.WhenAll(first.RunOnceAsync(Ct), second.RunOnceAsync(Ct));
        Assert.Equal(1, unlockedCounts.Sum());

        var afterUnlock = await ReadOffersAsync(host.Services, organizationId,
            [.. expiredIds, processedSessionId, activeSessionId, inFlightSessionId]);
        Assert.All(expiredIds, id => Assert.Null(afterUnlock[id]));
        Assert.Null(afterUnlock[processedSessionId]);
        Assert.Equal("enc:active-offer", afterUnlock[activeSessionId]);
        Assert.Equal("enc:inflight-offer", afterUnlock[inFlightSessionId]);
    }

    private static WhatsAppMessage FlowReply(WhatsAppChannel channel, WhatsAppContact contact, DateTime occurred, DateTime received) =>
        WhatsAppMessage.Create(channel.PhoneNumberId, "wamid." + Guid.NewGuid(), WhatsAppMessage.InboundEventType,
            WhatsAppMessageDirection.Inbound, WhatsAppMessageKind.Interactive, WhatsAppMessageStatus.Pending,
            occurred, received, contact.Id, channelId: channel.Id, protectedFlowResponse: "enc:reply");

    [Theory]
    [InlineData("webhook")]
    [InlineData("queued")]
    [InlineData("postponed")]
    [InlineData("linked")]
    [InlineData("suspended")]
    [InlineData("closed")]
    [InlineData("exhausted")]
    [InlineData("late")]
    public async Task Expired_offer_and_location_survive_only_while_a_timely_reply_can_still_run(string stage)
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2044, 6, 15, 14, 0, 0, TimeSpan.Zero));
        await using var host = WhatsAppPrivacyFixture.Host(factory, clock);
        var now = clock.GetUtcNow().UtcDateTime;
        var expires = now.AddHours(stage == "exhausted" ? -1 : -25);
        var (tenant, channel, contact, session) = await SeedOfferAsync(host.Services, expires);
        var inbound = FlowReply(channel, contact, stage == "late" ? expires.AddSeconds(1) : expires, now.AddMinutes(-5));
        var lease = Guid.NewGuid();
        var job = CreateCleanupJob(host.Services);
        await using var writer = host.Services.CreateAsyncScope();
        var sp = writer.ServiceProvider;
        using var enter = sp.GetRequiredService<ITenantScope>().Enter(tenant);
        var result = await sp.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            var db = sp.GetRequiredService<ApplicationDbContext>();
            await sp.GetRequiredService<IExternalLoginLock>().LockPhoneAsync(PhoneNumber.Create(contact.WaId).Value, ct);
            db.Add(inbound);
            if (stage == "webhook")
            {
                await job.RunOnceAsync(ct).WaitAsync(TimeSpan.FromSeconds(15), ct);
                Assert.NotNull((await ReadOffersAsync(host.Services, tenant, [session.Id]))[session.Id]);
            }
            if (stage is "postponed" or "linked" or "exhausted")
            {
                Assert.True(inbound.TryLease(lease, now, TimeSpan.FromMinutes(1)));
                if (stage == "postponed") Assert.True(inbound.Postpone(lease, now, TimeSpan.FromHours(1)));
                else
                {
                    var reply = WhatsAppChatMessage.InboundForm(session.ConversationId, inbound.Wamid, session.Id, expires);
                    db.Add(reply);
                    var tracked = await db.Set<WhatsAppFlowSession>().SingleAsync(s => s.Id == session.Id, ct);
                    tracked.AttachResponse(reply.Id);
                    Assert.True(inbound.RescheduleFlowReply(lease, now, stage == "linked" ? TimeSpan.FromMinutes(1) : null,
                        WhatsAppMessageStatus.Failed));
                }
            }
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(result.IsSuccess);

        if (stage is "suspended" or "closed")
            await WhatsAppPrivacyFixture.TransactionAsync(host.Services, async (services, ct) =>
            {
                var organization = await services.GetRequiredService<ITenantRepository>().GetByIdAsync(tenant, ct);
                Assert.True(organization!.Suspend().IsSuccess);
                if (stage == "closed") Assert.True(organization.Close().IsSuccess);
            }, Ct);

        await job.RunOnceAsync(Ct);
        await using var scope = host.Services.CreateAsyncScope();
        using var tenantScope = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenant);
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var row = await db.Set<WhatsAppFlowSession>().AsNoTracking().SingleAsync(s => s.Id == session.Id, Ct);
        if (stage is not ("exhausted" or "late"))
        {
            Assert.Equal(session.ProtectedOffer, row.ProtectedOffer);
            Assert.Equal(session.ProtectedLocation, row.ProtectedLocation);
            clock.Advance(TimeSpan.FromHours(2));
            await WhatsAppPrivacyFixture.TransactionAsync(host.Services, async (sp, ct) =>
            {
                var entry = await sp.GetRequiredService<ApplicationDbContext>().Set<WhatsAppMessage>()
                    .SingleAsync(m => m.Id == inbound.Id, ct);
                var next = clock.GetUtcNow().UtcDateTime;
                Assert.True(entry.TryLease(lease, next, TimeSpan.FromMinutes(1)));
                Assert.True(entry.Complete(lease, next));
            }, Ct);
            await job.RunOnceAsync(Ct);
            row = await db.Set<WhatsAppFlowSession>().AsNoTracking().SingleAsync(s => s.Id == session.Id, Ct);
        }
        Assert.Null(row.ProtectedOffer);
        Assert.Null(row.ProtectedLocation);
    }

    private async Task<(Guid, WhatsAppChannel, WhatsAppContact, WhatsAppFlowSession)> SeedOfferAsync(
        IServiceProvider services, DateTime expires)
    {
        var sent = expires.AddHours(-1);
        var phone = PhoneNumber.Create(WhatsAppAttentionJourney.NewPhone()).Value;
        var contact = WhatsAppContact.Create(phone, sent);
        Guid owner = default;
        await WhatsAppPrivacyFixture.TransactionAsync(services, async (sp, ct) =>
            owner = (await sp.GetRequiredService<IUserRepository>().CreateAsync(null, "es-AR", "UTC", ct)).Id, Ct);
        var account = new AccountJourney(owner, Email.Create($"wa-{Guid.NewGuid():N}@example.test").Value);
        var tenant = await OrganizationJourney.StageAsync(factory, account, "WA Ingreso", Ct);
        var number = WhatsAppAttentionJourney.NewNumberId();
        var channel = WhatsAppChannel.Connect(tenant, null, number, "waba-" + number,
            PhoneNumber.Create(WhatsAppAttentionJourney.NewPhone()).Value, "Oferta", false, true,
            WhatsAppChannelSource.Signup, "America/Argentina/Buenos_Aires", sent);
        var customer = WhatsAppCustomer.Create(phone, sent);
        var chat = WhatsAppChat.ForCustomer(channel.Id, phone, customer.Id, sent);
        var binding = WhatsAppFlowBinding.Create(Guid.NewGuid(), Guid.NewGuid(), channel.WabaId, "Reserva",
            WhatsAppFlowLimits.Profile, NewHex64(), "[]", sent);
        var session = WhatsAppFlowSession.CreateForCustomer(chat.Id, customer.Id, owner, binding.VersionId, 1, binding.Id,
            "Reserva", "es-AR", NewHex64(), sent, expires, "enc:offer", NewHex64());
        session.RequestLocation("enc:location");
        session.ResolveLocation("enc:point");
        await using var scope = services.CreateAsyncScope();
        using var enter = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenant);
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(ct =>
        {
            scope.ServiceProvider.GetRequiredService<ISecurityEventRepository>().Add(
                SecurityEvent.ForTenantFeatures(AuditActorKind.System, Guid.Empty, tenant, "Test channel", sent));
            scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().AddRange(channel, contact, customer, chat, binding, session);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        return (tenant, channel, contact, session);
    }

    [Fact]
    public async Task Ninety_day_retention_clears_protected_flow_response_of_a_processed_nfm_reply_without_text_and_keeps_unprocessed()
    {
        await using var host = WhatsAppPrivacyFixture.Host(factory);
        var nowUtc = WhatsAppPrivacyFixture.NowUtc;

        var processedNfm = WhatsAppMessage.Create(
            "retention-nfm",
            "wamid.nfm.done." + Guid.NewGuid().ToString("N"),
            WhatsAppMessage.InboundEventType,
            WhatsAppMessageDirection.Inbound,
            WhatsAppMessageKind.Interactive,
            WhatsAppMessageStatus.Pending,
            nowUtc.AddDays(-91),
            nowUtc.AddDays(-91),
            protectedFlowResponse: "protected-nfm-done");
        var lease = Guid.NewGuid();
        Assert.True(processedNfm.TryLease(lease, processedNfm.ReceivedAtUtc, TimeSpan.FromMinutes(1)));
        Assert.True(processedNfm.Complete(lease, processedNfm.ReceivedAtUtc));
        Assert.Null(processedNfm.EncryptedText);
        Assert.Null(processedNfm.EncryptedProfileName);

        var unprocessedNfm = WhatsAppMessage.Create(
            "retention-nfm",
            "wamid.nfm.pending." + Guid.NewGuid().ToString("N"),
            WhatsAppMessage.InboundEventType,
            WhatsAppMessageDirection.Inbound,
            WhatsAppMessageKind.Interactive,
            WhatsAppMessageStatus.Pending,
            nowUtc.AddDays(-91),
            nowUtc.AddDays(-91),
            encryptedProfileName: "enc-profile-name",
            protectedFlowResponse: "protected-nfm-pending");

        var recentProcessedNfm = WhatsAppMessage.Create(
            "retention-nfm",
            "wamid.nfm.recent." + Guid.NewGuid().ToString("N"),
            WhatsAppMessage.InboundEventType,
            WhatsAppMessageDirection.Inbound,
            WhatsAppMessageKind.Interactive,
            WhatsAppMessageStatus.Pending,
            nowUtc.AddDays(-89),
            nowUtc.AddDays(-89),
            protectedFlowResponse: "protected-nfm-recent");
        var recentLease = Guid.NewGuid();
        Assert.True(recentProcessedNfm.TryLease(recentLease, recentProcessedNfm.ReceivedAtUtc, TimeSpan.FromMinutes(1)));
        Assert.True(recentProcessedNfm.Complete(recentLease, recentProcessedNfm.ReceivedAtUtc));

        await WhatsAppPrivacyFixture.TransactionAsync(host.Services, (services, _) =>
        {
            services.GetRequiredService<ApplicationDbContext>().AddRange(processedNfm, unprocessedNfm, recentProcessedNfm);
            return Task.CompletedTask;
        }, Ct);

        await using (var scope = host.Services.CreateAsyncScope())
        {
            var cleared = await scope.ServiceProvider.GetRequiredService<IWhatsAppMessageRetentionService>()
                .ClearExpiredTextsAsync(Ct);
            Assert.True(cleared.IsSuccess);
            Assert.True(cleared.Value >= 1);
        }

        await using var verify = host.Services.CreateAsyncScope();
        var ids = new[] { processedNfm.Id, unprocessedNfm.Id, recentProcessedNfm.Id };
        var stored = await verify.ServiceProvider.GetRequiredService<ApplicationDbContext>()
            .Set<WhatsAppMessage>()
            .AsNoTracking()
            .Where(row => ids.Contains(row.Id))
            .ToDictionaryAsync(row => row.Id, Ct);

        Assert.Null(stored[processedNfm.Id].ProtectedFlowResponse);
        Assert.NotNull(stored[processedNfm.Id].ProcessedAtUtc);
        Assert.Equal("protected-nfm-pending", stored[unprocessedNfm.Id].ProtectedFlowResponse);
        Assert.Equal("protected-nfm-recent", stored[recentProcessedNfm.Id].ProtectedFlowResponse);
    }

    [Fact]
    public async Task Account_deletion_in_organization_forgets_sent_by_and_recipient_user_ids_in_flow_sessions()
    {
        await using var host = WhatsAppPrivacyFixture.Host(factory);
        var nowUtc = WhatsAppPrivacyFixture.NowUtc;

        Guid ownerId = Guid.Empty, senderId = Guid.Empty, recipientId = Guid.Empty, colleagueId = Guid.Empty, customerAccountId = Guid.Empty;
        await WhatsAppPrivacyFixture.TransactionAsync(host.Services, async (services, ct) =>
        {
            var users = services.GetRequiredService<IUserRepository>();
            ownerId = (await users.CreateAsync("Dueña Baja WA", "es-AR", "America/Argentina/Buenos_Aires", ct)).Id;
            senderId = (await users.CreateAsync("Operador Saliente", "es-AR", "America/Argentina/Buenos_Aires", ct)).Id;
            recipientId = (await users.CreateAsync("Empleado Saliente", "es-AR", "America/Argentina/Buenos_Aires", ct)).Id;
            colleagueId = (await users.CreateAsync("Colega Activa", "es-AR", "America/Argentina/Buenos_Aires", ct)).Id;
            customerAccountId = (await users.CreateAsync("Cuenta de cliente", "es-AR", "America/Argentina/Buenos_Aires", ct)).Id;
        }, Ct);

        var owner = new AccountJourney(ownerId, Email.Create("wa-del-" + Guid.NewGuid().ToString("N")[..6] + "@example.test").Value);
        var organizationId = await OrganizationJourney.StageAsync(factory, owner, "WA Baja Sesiones", Ct);

        var channelPhoneId = WhatsAppAttentionJourney.NewNumberId();
        var channel = WhatsAppChannel.Connect(
            organizationId,
            null,
            channelPhoneId,
            "waba-" + channelPhoneId,
            PhoneNumber.Create(WhatsAppAttentionJourney.NewPhone()).Value,
            "Org Baja",
            false,
            true,
            WhatsAppChannelSource.Signup,
            "America/Argentina/Buenos_Aires",
            nowUtc);

        await WhatsAppPrivacyFixture.TransactionAsync(host.Services, (services, _) =>
        {
            services.GetRequiredService<ISecurityEventRepository>().Add(
                SecurityEvent.ForTenantFeatures(AuditActorKind.System, Guid.Empty, organizationId, "Test channel", nowUtc));
            services.GetRequiredService<ApplicationDbContext>().Add(channel);
            return Task.CompletedTask;
        }, Ct);

        Guid senderToRecipientId = Guid.Empty;
        Guid colleagueToRecipientId = Guid.Empty;
        Guid senderToCustomerId = Guid.Empty;
        Guid customerId = Guid.Empty;
        Guid memberLocationId = Guid.Empty, customerLocationId = Guid.Empty, otherLocationId = Guid.Empty;
        const string point = """{"latitude":-34.6,"longitude":-58.4}""";

        await using (var setup = host.Services.CreateAsyncScope())
        {
            using var tenantScope = setup.ServiceProvider.GetRequiredService<ITenantScope>().Enter(organizationId);
            await setup.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(ct =>
            {
                var db = setup.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var memberPhone = PhoneNumber.Create(WhatsAppAttentionJourney.NewPhone()).Value;
                var customerPhone = PhoneNumber.Create(WhatsAppAttentionJourney.NewPhone()).Value;
                var customer = WhatsAppCustomer.Create(customerPhone, nowUtc);
                customerId = customer.Id;
                var internalChat = WhatsAppChat.ForMember(channel.Id, memberPhone, recipientId, nowUtc);
                var customerChat = WhatsAppChat.ForCustomer(channel.Id, customerPhone, customer.Id, nowUtc);
                var binding = WhatsAppFlowBinding.Create(
                    Guid.NewGuid(),
                    Guid.NewGuid(),
                    channel.WabaId,
                    "Relevamiento · v1 · ab63a1f9",
                    WhatsAppFlowLimits.Profile,
                    NewHex64(),
                    "[]",
                    nowUtc);

                var s1 = WhatsAppFlowSession.CreateForMember(
                    internalChat.Id,
                    recipientId,
                    senderId,
                    binding.VersionId,
                    1,
                    binding.Id,
                    "Relevamiento",
                    "es-AR",
                    NewHex64(),
                    nowUtc,
                    nowUtc.AddHours(24),
                    protectedOffer: null,
                    offerHash: null);
                s1.Complete(Guid.NewGuid(), Guid.NewGuid(), "REL-000001");
                s1.SetProtectedPrefill("enc:prefill-member");
                senderToRecipientId = s1.Id;

                var s2 = WhatsAppFlowSession.CreateForMember(
                    internalChat.Id,
                    recipientId,
                    colleagueId,
                    binding.VersionId,
                    1,
                    binding.Id,
                    "Relevamiento",
                    "es-AR",
                    NewHex64(),
                    nowUtc,
                    nowUtc.AddHours(24),
                    protectedOffer: null,
                    offerHash: null);
                colleagueToRecipientId = s2.Id;

                var s3 = WhatsAppFlowSession.CreateForCustomer(
                    customerChat.Id,
                    customer.Id,
                    senderId,
                    binding.VersionId,
                    1,
                    binding.Id,
                    "Relevamiento",
                    "es-AR",
                    NewHex64(),
                    nowUtc,
                    nowUtc.AddHours(24),
                    protectedOffer: null,
                    offerHash: null);
                senderToCustomerId = s3.Id;
                s3.RequestLocation("enc:pending");
                s3.ResolveLocation("enc:point", customerAccountId);
                s3.SetProtectedPrefill("enc:prefill-customer");

                var memberLocation = WhatsAppChatMessage.InboundLocation(internalChat.Id, "wamid." + Guid.NewGuid(), s1.Id, point, nowUtc);
                var customerLocation = WhatsAppChatMessage.InboundLocation(customerChat.Id, "wamid." + Guid.NewGuid(), s3.Id, point, nowUtc,
                    customerAccountId);
                var otherLocation = WhatsAppChatMessage.InboundLocation(customerChat.Id, "wamid." + Guid.NewGuid(), null, point, nowUtc);
                memberLocationId = memberLocation.Id;
                customerLocationId = customerLocation.Id;
                otherLocationId = otherLocation.Id;
                db.AddRange(customer, internalChat, customerChat, binding, s1, s2, s3, memberLocation, customerLocation, otherLocation);
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, Ct);
        }

        // Baja del operador que envió (idempotente en dos pasadas).
        for (var pass = 0; pass < 2; pass++)
        {
            await RunWhatsAppAccountDeletionAsync(host.Services, organizationId, senderId, nowUtc);
        }

        var afterSenderDeleted = await ReadSessionUsersAsync(host.Services, organizationId,
            [senderToRecipientId, colleagueToRecipientId, senderToCustomerId]);
        Assert.Equal(((Guid?)null, (Guid?)recipientId, (Guid?)null), afterSenderDeleted[senderToRecipientId]);
        Assert.Equal(((Guid?)colleagueId, (Guid?)recipientId, (Guid?)null), afterSenderDeleted[colleagueToRecipientId]);
        Assert.Equal(((Guid?)null, (Guid?)null, (Guid?)customerId), afterSenderDeleted[senderToCustomerId]);

        // Baja del empleado destinatario: olvida el usuario y sus coordenadas, conservando la sesión, el comprobante y el mensaje.
        await RunWhatsAppAccountDeletionAsync(host.Services, organizationId, recipientId, nowUtc);

        await using var verify = host.Services.CreateAsyncScope();
        using var enterVerify = verify.ServiceProvider.GetRequiredService<ITenantScope>().Enter(organizationId);
        var verifyDb = verify.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var sessions = await verifyDb.Set<WhatsAppFlowSession>()
            .AsNoTracking()
            .Where(row => row.Id == senderToRecipientId || row.Id == colleagueToRecipientId)
            .ToDictionaryAsync(row => row.Id, Ct);

        Assert.Null(sessions[senderToRecipientId].SentByUserId);
        Assert.Null(sessions[senderToRecipientId].RecipientUserId);
        Assert.Null(sessions[senderToRecipientId].ProtectedPrefill);
        Assert.Equal("REL-000001", sessions[senderToRecipientId].RecordNumber);
        Assert.Equal(colleagueId, sessions[colleagueToRecipientId].SentByUserId);
        Assert.Null(sessions[colleagueToRecipientId].RecipientUserId);

        var locations = await verifyDb.Set<WhatsAppChatMessage>().AsNoTracking()
            .Where(row => row.Id == memberLocationId || row.Id == customerLocationId)
            .ToDictionaryAsync(row => row.Id, Ct);
        Assert.Equal(WhatsAppChatMessageKind.Location, locations[memberLocationId].Kind);
        Assert.Null(locations[memberLocationId].Text);
        Assert.Equal(point, locations[customerLocationId].Text);

        for (var pass = 0; pass < 2; pass++)
        {
            await RunWhatsAppAccountDeletionAsync(host.Services, organizationId, customerAccountId, nowUtc);
        }

        var customerSession = await verifyDb.Set<WhatsAppFlowSession>().AsNoTracking().SingleAsync(row => row.Id == senderToCustomerId, Ct);
        Assert.Equal(customerId, customerSession.RecipientContactId);
        Assert.Null(customerSession.ProtectedLocation);
        Assert.Null(customerSession.ProtectedPrefill);
        Assert.Null(customerSession.LocationAccountId);
        var remaining = await verifyDb.Set<WhatsAppChatMessage>().AsNoTracking()
            .Where(row => row.Id == customerLocationId || row.Id == otherLocationId)
            .ToDictionaryAsync(row => row.Id, Ct);
        Assert.Equal(WhatsAppChatMessageKind.Location, remaining[customerLocationId].Kind);
        Assert.Null(remaining[customerLocationId].Text);
        Assert.Null(remaining[customerLocationId].LocationAccountId);
        Assert.Equal(point, remaining[otherLocationId].Text);
    }

    internal static WhatsAppFlowSessionCleanupJob CreateCleanupJob(IServiceProvider services) =>
        new(
            services.GetRequiredService<IServiceScopeFactory>(),
            services.GetRequiredService<TenantJobRunner>(),
            NullLogger<WhatsAppFlowSessionCleanupJob>.Instance);

    private static async Task<Dictionary<Guid, string?>> ReadOffersAsync(
        IServiceProvider services,
        Guid organizationId,
        IReadOnlyCollection<Guid> sessionIds)
    {
        await using var scope = services.CreateAsyncScope();
        using var enter = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(organizationId);
        var ids = sessionIds.ToArray();
        return await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>()
            .Set<WhatsAppFlowSession>()
            .AsNoTracking()
            .Where(row => ids.Contains(row.Id))
            .ToDictionaryAsync(row => row.Id, row => row.ProtectedOffer ?? row.ProtectedLocation, Ct);
    }

    private static async Task<Dictionary<Guid, (Guid? SentBy, Guid? RecipientUser, Guid? RecipientContact)>> ReadSessionUsersAsync(
        IServiceProvider services,
        Guid organizationId,
        IReadOnlyCollection<Guid> sessionIds)
    {
        await using var scope = services.CreateAsyncScope();
        using var enter = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(organizationId);
        var ids = sessionIds.ToArray();
        return await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>()
            .Set<WhatsAppFlowSession>()
            .AsNoTracking()
            .Where(row => ids.Contains(row.Id))
            .ToDictionaryAsync(
                row => row.Id,
                row => (row.SentByUserId, row.RecipientUserId, row.RecipientContactId),
                Ct);
    }

    private static async Task RunWhatsAppAccountDeletionAsync(
        IServiceProvider services,
        Guid organizationId,
        Guid userId,
        DateTime nowUtc)
    {
        await using var scope = services.CreateAsyncScope();
        var provider = scope.ServiceProvider;
        using var enter = provider.GetRequiredService<ITenantScope>().Enter(organizationId);
        var participant = Assert.Single(provider.GetServices<IAccountDeletionParticipant>(),
            candidate => candidate.GetType().Name == "WhatsAppAccountDeletionParticipant");
        await provider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            await participant.ExecuteAsync(new AccountDeletionContext(userId, nowUtc, organizationId, TenantKind.Business), ct);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
    }

    private static async Task SetTenantRlsAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid tenantId)
    {
        await using var cmd = new NpgsqlCommand("SELECT set_config('app.tenant_id', @tenant, true)", connection, transaction);
        cmd.Parameters.AddWithValue("tenant", tenantId.ToString("D"));
        await cmd.ExecuteScalarAsync(Ct);
    }

    private static string NewHex64() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
}

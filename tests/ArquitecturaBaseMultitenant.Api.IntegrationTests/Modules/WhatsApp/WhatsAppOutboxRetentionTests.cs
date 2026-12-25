using System.Net;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Seed;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

[Collection(ManualJobsGroup.Name)]
public sealed class WhatsAppOutboxRetentionTests(ManualJobsFixture fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Outbox_purge_consolidates_chats_uncertain_review_and_broadcasts_before_delete()
    {
        await fixture.Factory.Services.SeedDatabaseAsync(Ct);
        var graph = new FakeGraph();
        await using var host = WhatsAppAttentionJourney.Host(fixture.Factory, graph);
        using var client = WhatsAppAttentionJourney.Client(host);

        var (owner, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(fixture.Factory, host, client, Ct);
        var oldAtUtc = host.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime.AddDays(-45);
        var numberId = WhatsAppAttentionJourney.NewNumberId();

        var orgChannel = WhatsAppChannel.Connect(tenantId, null, numberId, "waba-" + numberId,
            PhoneNumber.Create("+5491130000010").Value, "Org Consolidation", false, true, WhatsAppChannelSource.Signup,
            "America/Argentina/Buenos_Aires", oldAtUtc);
        var platChannel = WhatsAppChannel.Connect(null, null, "plat-" + numberId, "waba-plat-" + numberId,
            PhoneNumber.Create("+5491130000011").Value, "Plat Consolidation", false, true, WhatsAppChannelSource.Configuration,
            WhatsAppChannel.PlatformUsageTimeZoneId, oldAtUtc);

        var platUncertainOutbox = EnqueueTest("whatsapp", "p1", oldAtUtc);
        var platReadOutbox = EnqueueTest("whatsapp", "p2", oldAtUtc);
        var orgDeliveredOutbox = EnqueueTest("whatsapp", "o1", oldAtUtc, tenantId: tenantId);
        var orgUncertainOutbox = EnqueueTest("whatsapp", "o2", oldAtUtc, tenantId: tenantId);
        var orgFailedOutbox = EnqueueTest("whatsapp", "o3", oldAtUtc, tenantId: tenantId);
        var orgPreserveFailedOutbox = EnqueueTest("whatsapp", "o4", oldAtUtc, tenantId: tenantId);

        var bDeliveredOutbox = EnqueueTest("whatsapp", "b1", oldAtUtc, tenantId: tenantId);
        var bReadOutbox = EnqueueTest("whatsapp", "b2", oldAtUtc, tenantId: tenantId);
        var bFailedOutbox = EnqueueTest("whatsapp", "b3", oldAtUtc, tenantId: tenantId);
        var bUncertainOutbox = EnqueueTest("whatsapp", "b4", oldAtUtc, tenantId: tenantId);
        var bRepliedOutbox = EnqueueTest("whatsapp", "b5", oldAtUtc, tenantId: tenantId);
        var bUnsubscribedOutbox = EnqueueTest("whatsapp", "b6", oldAtUtc, tenantId: tenantId);

        platReadOutbox.MarkSent(oldAtUtc);
        orgDeliveredOutbox.MarkSent(oldAtUtc);
        orgPreserveFailedOutbox.MarkSent(oldAtUtc);
        bDeliveredOutbox.MarkSent(oldAtUtc);
        bReadOutbox.MarkSent(oldAtUtc);
        bRepliedOutbox.MarkSent(oldAtUtc);

        var platReadAccepted = WhatsAppMessage.Create(platChannel.PhoneNumberId, "wamid-p-read", "accepted",
            WhatsAppMessageDirection.Outbound, WhatsAppMessageKind.Text, WhatsAppMessageStatus.Read, oldAtUtc, oldAtUtc,
            outboxMessageId: platReadOutbox.Id, channelId: platChannel.Id);
        var orgDeliveredAccepted = WhatsAppMessage.Create(orgChannel.PhoneNumberId, "wamid-o-del", "accepted",
            WhatsAppMessageDirection.Outbound, WhatsAppMessageKind.Text, WhatsAppMessageStatus.Delivered, oldAtUtc, oldAtUtc,
            outboxMessageId: orgDeliveredOutbox.Id, channelId: orgChannel.Id);
        var bDeliveredAccepted = WhatsAppMessage.Create(orgChannel.PhoneNumberId, "wamid-b-del", "accepted",
            WhatsAppMessageDirection.Outbound, WhatsAppMessageKind.Template, WhatsAppMessageStatus.Delivered, oldAtUtc, oldAtUtc,
            outboxMessageId: bDeliveredOutbox.Id, channelId: orgChannel.Id);
        var bReadAccepted = WhatsAppMessage.Create(orgChannel.PhoneNumberId, "wamid-b-read", "accepted",
            WhatsAppMessageDirection.Outbound, WhatsAppMessageKind.Template, WhatsAppMessageStatus.Read, oldAtUtc, oldAtUtc,
            outboxMessageId: bReadOutbox.Id, channelId: orgChannel.Id);

        var platChat = PlatformWhatsAppChat.Create(platChannel.Id, PhoneNumber.Create("+5491150000001").Value, oldAtUtc);
        var platUncertainMsg = PlatformWhatsAppChatMessage.Outbound(platChat.Id, WhatsAppChatMessageKind.Text,
            owner.UserId, "Operador", "Sin confirmar plat", platUncertainOutbox.Id, null, oldAtUtc);
        var platReadMsg = PlatformWhatsAppChatMessage.Outbound(platChat.Id, WhatsAppChatMessageKind.Text,
            owner.UserId, "Operador", "Leido plat", platReadOutbox.Id, null, oldAtUtc);

        OutboxMessage[] allOutbox =
        [
            platUncertainOutbox, platReadOutbox, orgDeliveredOutbox, orgUncertainOutbox, orgFailedOutbox, orgPreserveFailedOutbox,
            bDeliveredOutbox, bReadOutbox, bFailedOutbox, bUncertainOutbox, bRepliedOutbox, bUnsubscribedOutbox
        ];

        await OutboxPrivacyFixture.TransactionAsync(host.Services, (services, _) =>
        {
            var db = services.GetRequiredService<ApplicationDbContext>();
            var events = services.GetRequiredService<ISecurityEventRepository>();
            events.Add(SecurityEvent.ForPlatformSettings(AuditActorKind.System, Guid.Empty, "Test platform channel", oldAtUtc));
            events.Add(SecurityEvent.ForTenantFeatures(AuditActorKind.System, Guid.Empty, tenantId, "Test org channel", oldAtUtc));
            db.AddRange(orgChannel, platChannel, platReadAccepted, orgDeliveredAccepted, bDeliveredAccepted, bReadAccepted,
                platChat, platUncertainMsg, platReadMsg);
            db.OutboxMessages.AddRange(allOutbox);
            return Task.CompletedTask;
        }, Ct);

        Guid[] uncertainOutboxIds = [platUncertainOutbox.Id, orgUncertainOutbox.Id, bUncertainOutbox.Id];
        Guid[] failedOutboxIds = [orgFailedOutbox.Id, bFailedOutbox.Id, bUnsubscribedOutbox.Id];
        await using (var scope = host.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await db.Database.ExecuteSqlAsync($"""
                UPDATE platform."OutboxMessages"
                SET "Status" = 'Uncertain', "NextAttemptAtUtc" = NULL, "LeaseId" = NULL, "ClosedAtUtc" = {oldAtUtc}
                WHERE "Id" = ANY({uncertainOutboxIds});
                UPDATE platform."OutboxMessages"
                SET "Status" = 'Failed', "NextAttemptAtUtc" = NULL, "LastErrorCode" = {WhatsAppSendFailures.Undeliverable}, "LeaseId" = NULL,
                    "ClosedAtUtc" = {oldAtUtc}
                WHERE "Id" = ANY({failedOutboxIds});
                """, Ct);
        }

        Guid orgChatId = Guid.Empty;
        Guid orgDeliveredMsgId = Guid.Empty;
        Guid orgUncertainMsgId = Guid.Empty;
        Guid orgFailedMsgId = Guid.Empty;
        Guid orgPreserveFailedMsgId = Guid.Empty;
        Guid broadcastId = Guid.Empty;
        Guid[] recipientIds = [];

        await using (var scope = host.Services.CreateAsyncScope())
        {
            using var tenantScope = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
            {
                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var customer = WhatsAppCustomer.Create(PhoneNumber.Create("+5491150000002").Value, oldAtUtc);
                var chat = WhatsAppChat.ForCustomer(orgChannel.Id, PhoneNumber.Create("+5491150000002").Value, customer.Id, oldAtUtc);
                orgChatId = chat.Id;

                var m1 = WhatsAppChatMessage.Outbound(chat.Id, WhatsAppChatMessageKind.Text, owner.UserId, "Dueña", "Entregado", orgDeliveredOutbox.Id, null, oldAtUtc);
                var m2 = WhatsAppChatMessage.Outbound(chat.Id, WhatsAppChatMessageKind.Text, owner.UserId, "Dueña", "Dudoso", orgUncertainOutbox.Id, null, oldAtUtc);
                var m3 = WhatsAppChatMessage.Outbound(chat.Id, WhatsAppChatMessageKind.Text, owner.UserId, "Dueña", "Fallido", orgFailedOutbox.Id, null, oldAtUtc);
                var m4 = WhatsAppChatMessage.Outbound(chat.Id, WhatsAppChatMessageKind.Text, owner.UserId, "Dueña", "Ya fallido", orgPreserveFailedOutbox.Id, null, oldAtUtc);
                m4.ApplyDelivery(WhatsAppChatMessageStatus.Failed, null, WhatsAppSendFailures.Rejected);
                orgDeliveredMsgId = m1.Id; orgUncertainMsgId = m2.Id; orgFailedMsgId = m3.Id; orgPreserveFailedMsgId = m4.Id;

                var broadcast = WhatsAppBroadcast.Create("Consolidación", Guid.NewGuid(), "Promo", [],
                    WhatsAppAudienceKind.AllAccepting, null, null, 6, new Money(0.6m, CurrencyCode.Create("USD").Value));
                broadcastId = broadcast.Id;
                OutboxMessage[] bOutboxes = [bDeliveredOutbox, bReadOutbox, bFailedOutbox, bUncertainOutbox, bRepliedOutbox, bUnsubscribedOutbox];
                var recipients = bOutboxes.Select((ob, idx) =>
                {
                    var r = WhatsAppBroadcastRecipient.Create(broadcast.Id, Guid.NewGuid(),
                        PhoneNumber.Create($"+549115000010{idx}").Value, oldAtUtc);
                    r.MarkSent(ob.Id, oldAtUtc);
                    return r;
                }).ToArray();
                recipients[4].MarkReplied(oldAtUtc.AddMinutes(5));
                recipients[5].MarkUnsubscribed(oldAtUtc.AddMinutes(5));
                recipientIds = [.. recipients.Select(r => r.Id)];

                db.AddRange(customer, chat, m1, m2, m3, m4, broadcast);
                db.AddRange(recipients);
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, Ct);
        }

        var worker = ActivatorUtilities.CreateInstance<OutboxRetentionJob>(host.Services);
        Assert.True(await worker.PurgeOnceAsync(Ct) >= allOutbox.Length);

        await using (var verify = host.Services.CreateAsyncScope())
        {
            var db = verify.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Guid[] allIds = [.. allOutbox.Select(o => o.Id)];
            Assert.Equal(0, await db.OutboxMessages.AsNoTracking().CountAsync(x => allIds.Contains(x.Id), Ct));

            var savedPlatUncertain = await db.Set<PlatformWhatsAppChatMessage>().AsNoTracking().SingleAsync(m => m.Id == platUncertainMsg.Id, Ct);
            var savedPlatRead = await db.Set<PlatformWhatsAppChatMessage>().AsNoTracking().SingleAsync(m => m.Id == platReadMsg.Id, Ct);
            Assert.Equal(WhatsAppChatMessageStatus.Uncertain, savedPlatUncertain.Status);
            Assert.Equal((WhatsAppChatMessageStatus.Read, "wamid-p-read"), (savedPlatRead.Status, savedPlatRead.Wamid));

            using var tenantScope = verify.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
            var orgMsgs = await db.Set<WhatsAppChatMessage>().AsNoTracking()
                .Where(m => m.ChatId == orgChatId)
                .ToDictionaryAsync(m => m.Id, Ct);
            Assert.Equal((WhatsAppChatMessageStatus.Delivered, "wamid-o-del"), (orgMsgs[orgDeliveredMsgId].Status, orgMsgs[orgDeliveredMsgId].Wamid));
            Assert.Equal(WhatsAppChatMessageStatus.Uncertain, orgMsgs[orgUncertainMsgId].Status);
            Assert.Equal((WhatsAppChatMessageStatus.Failed, WhatsAppSendFailures.Undeliverable),
                (orgMsgs[orgFailedMsgId].Status, orgMsgs[orgFailedMsgId].FailureReason));
            Assert.Equal((WhatsAppChatMessageStatus.Failed, WhatsAppSendFailures.Rejected),
                (orgMsgs[orgPreserveFailedMsgId].Status, orgMsgs[orgPreserveFailedMsgId].FailureReason));

            var savedRecipients = await db.Set<WhatsAppBroadcastRecipient>().AsNoTracking()
                .Where(r => r.BroadcastId == broadcastId)
                .ToDictionaryAsync(r => r.Id, Ct);
            Assert.Equal(WhatsAppRecipientStatus.Delivered, savedRecipients[recipientIds[0]].Status);
            Assert.Equal(WhatsAppRecipientStatus.Read, savedRecipients[recipientIds[1]].Status);
            Assert.Equal((WhatsAppRecipientStatus.Failed, WhatsAppSendFailures.Undeliverable),
                (savedRecipients[recipientIds[2]].Status, savedRecipients[recipientIds[2]].FailureReason));
            Assert.Equal(WhatsAppRecipientStatus.Uncertain, savedRecipients[recipientIds[3]].Status);
            Assert.Equal(WhatsAppRecipientStatus.Replied, savedRecipients[recipientIds[4]].Status);
            Assert.Equal(WhatsAppRecipientStatus.Unsubscribed, savedRecipients[recipientIds[5]].Status);
        }

        // ReviewAsync post-purga del outbox sobre el mensaje que quedó Uncertain sigue funcionando por API.
        using var reviewResponse = await client.PostAsync(
            $"/api/organization/whatsapp/customers/conversations/{orgChatId}/messages/{orgUncertainMsgId}/review", null, Ct);
        Assert.Equal(HttpStatusCode.OK, reviewResponse.StatusCode);
        var reviewedJson = await WhatsAppAttentionJourney.JsonAsync(reviewResponse, Ct);
        Assert.Equal("Uncertain", reviewedJson.GetProperty("status").GetString());
        Assert.True(reviewedJson.TryGetProperty("reviewedAtUtc", out var revAt) && revAt.ValueKind == JsonValueKind.String);

        // Y la vista de difusión sigue mostrando el resumen consolidado tras desaparecer el outbox.
        using var broadcastResponse = await client.GetAsync($"/api/organization/whatsapp/broadcasts/{broadcastId}", Ct);
        Assert.Equal(HttpStatusCode.OK, broadcastResponse.StatusCode);
        var broadcastJson = await WhatsAppAttentionJourney.JsonAsync(broadcastResponse, Ct);
        var summary = broadcastJson.GetProperty("broadcast");
        Assert.Equal(3, summary.GetProperty("delivered").GetInt32());
        Assert.Equal(2, summary.GetProperty("read").GetInt32());
        Assert.Equal(1, summary.GetProperty("failed").GetInt32());
        Assert.Equal(1, summary.GetProperty("uncertain").GetInt32());
        Assert.Equal(1, summary.GetProperty("replied").GetInt32());
        Assert.Equal(1, summary.GetProperty("unsubscribed").GetInt32());
    }

    [Fact]
    public async Task A_whatsapp_row_without_organization_nor_acceptance_is_from_platform_and_does_not_sweep_every_organization()
    {
        await fixture.Factory.Services.SeedDatabaseAsync(Ct);
        await using var host = WhatsAppAttentionJourney.Host(fixture.Factory, new FakeGraph());
        var organizations = new List<Guid>();
        for (var index = 0; index < 3; index++)
        {
            using var client = WhatsAppAttentionJourney.Client(host);
            var (_, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(fixture.Factory, host, client, Ct);
            using (var connected = await WhatsAppAttentionJourney.ConnectAsync(client, WhatsAppAttentionJourney.NewNumberId(), Ct))
                Assert.Equal(HttpStatusCode.Created, connected.StatusCode);
            organizations.Add(tenantId);
        }

        // Un código vencido, rechazado o incierto: sin organización (desde KAN-113, la de una organización la lleva) y sin
        // «accepted» que lo ubique. Es el más viejo, así entra en el primer lote.
        var nowUtc = host.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var unscoped = EnqueueTest("whatsapp", "expired-code", nowUtc.AddDays(-4000));
        await OutboxPrivacyFixture.TransactionAsync(host.Services, (services, _) =>
        {
            services.GetRequiredService<ApplicationDbContext>().OutboxMessages.Add(unscoped);
            return Task.CompletedTask;
        }, Ct);
        await using (var scope = host.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Database.ExecuteSqlAsync($"""
                UPDATE platform."OutboxMessages"
                SET "Status" = 'Failed', "NextAttemptAtUtc" = NULL, "LastErrorCode" = {WhatsAppSendFailures.Rejected}, "LeaseId" = NULL,
                    "ClosedAtUtc" = {nowUtc.AddDays(-4000)}
                WHERE "Id" = {unscoped.Id}
                """, Ct);
        }

        await using (var scope = host.Services.CreateAsyncScope())
        {
            var plan = await scope.ServiceProvider.GetRequiredService<IOutboxRetentionService>().PlanExpiredBatchAsync(null, Ct);
            Assert.True(plan.IsSuccess);
            var item = Assert.Single(plan.Value.Items, row => row.Id == unscoped.Id);
            Assert.DoesNotContain(plan.Value.Organizations, organization => organization.ItemIds.Contains(unscoped.Id));
            Assert.Empty(plan.Value.Organizations.Select(organization => organization.OrganizationId).Intersect(organizations));
            // Con esa fila sola, el participante de WhatsApp no nombra ninguna organización: la consolida solo lo global.
            var participant = Assert.Single(scope.ServiceProvider.GetServices<IOutboxRetentionParticipant>()
                .OfType<WhatsAppOutboxRetentionParticipant>());
            Assert.Empty(await participant.ResolveOrganizationsAsync([item], Ct));
        }

        var worker = ActivatorUtilities.CreateInstance<OutboxRetentionJob>(host.Services);
        await worker.RunAsync(Ct);
        await using var verify = host.Services.CreateAsyncScope();
        Assert.False(await verify.ServiceProvider.GetRequiredService<ApplicationDbContext>().OutboxMessages.AsNoTracking()
            .AnyAsync(row => row.Id == unscoped.Id, Ct));
    }

    [Fact]
    public async Task Live_delivery_webhooks_propagate_delivered_and_read_to_platform_chats()
    {
        // Base propia: el número de Plataforma es uno solo, y la primera prueba de la clase deja el suyo en la base compartida.
        await using var isolated = new ApiFactory { BackgroundJobs = false };
        await isolated.InitializeAsync();
        await using var host = WhatsAppAttentionJourney.Host(isolated, new FakeGraph());
        await host.Services.SeedDatabaseAsync(Ct);
        using var anonymous = WhatsAppAttentionJourney.Client(host);
        var nowUtc = host.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var numberId = WhatsAppAttentionJourney.NewNumberId();
        var wamid = "wamid.live.platform." + Guid.NewGuid().ToString("N");

        var channel = WhatsAppChannel.Connect(null, null, numberId, "waba-" + numberId,
            PhoneNumber.Create(WhatsAppAttentionJourney.NewPhone()).Value, "Plataforma en vivo", false, true,
            WhatsAppChannelSource.Configuration, WhatsAppChannel.PlatformUsageTimeZoneId, nowUtc);
        var outbox = EnqueueTest("whatsapp", "platform-live", nowUtc);
        outbox.MarkSent(nowUtc);
        var chat = PlatformWhatsAppChat.Create(channel.Id, PhoneNumber.Create(WhatsAppAttentionJourney.NewPhone()).Value, nowUtc);
        var reply = PlatformWhatsAppChatMessage.Outbound(chat.Id, WhatsAppChatMessageKind.Text, null, null, "Hola", outbox.Id, null, nowUtc);
        await OutboxPrivacyFixture.TransactionAsync(host.Services, (services, _) =>
        {
            services.GetRequiredService<ISecurityEventRepository>().Add(
                SecurityEvent.ForPlatformSettings(AuditActorKind.System, Guid.Empty, "Test platform channel", nowUtc));
            var db = services.GetRequiredService<ApplicationDbContext>();
            db.AddRange(channel, chat, reply);
            db.OutboxMessages.Add(outbox);
            return Task.CompletedTask;
        }, Ct);
        await OutboxPrivacyFixture.TransactionAsync(host.Services, (services, ct) => services.GetServices<IOutboxDeliveryObserver>()
            .Single(observer => observer.Key == "whatsapp")
            .RecordAcceptedAsync(outbox.Id, OutboxDeliveryReceipt.Accepted(wamid, numberId, "Text"), nowUtc, ct), Ct);
        Assert.Equal(WhatsAppChatMessageStatus.Sent, await StatusAsync());

        // Lo del número de Plataforma se anota en la misma transacción del webhook, sin la cola de entrada.
        foreach (var (status, expected) in new[] { ("delivered", WhatsAppChatMessageStatus.Delivered), ("read", WhatsAppChatMessageStatus.Read) })
        {
            using (var response = await WhatsAppAttentionJourney.WebhookAsync(anonymous,
                WhatsAppAttentionJourney.Statuses(numberId, WhatsAppAttentionJourney.Status(wamid, status)), Ct))
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal(expected, await StatusAsync());
        }

        async Task<WhatsAppChatMessageStatus> StatusAsync()
        {
            await using var scope = host.Services.CreateAsyncScope();
            return (await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<PlatformWhatsAppChatMessage>().AsNoTracking()
                .SingleAsync(message => message.Id == reply.Id, Ct)).Status;
        }
    }

    [Fact]
    public async Task An_early_payment_failure_keeps_its_reason_on_the_platform_chat_when_the_acceptance_arrives_later()
    {
        // Base propia: el número de Plataforma es uno solo.
        await using var isolated = new ApiFactory { BackgroundJobs = false };
        await isolated.InitializeAsync();
        await using var host = WhatsAppAttentionJourney.Host(isolated, new FakeGraph());
        await host.Services.SeedDatabaseAsync(Ct);
        using var anonymous = WhatsAppAttentionJourney.Client(host);
        var nowUtc = host.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var numberId = WhatsAppAttentionJourney.NewNumberId();
        var wamid = "wamid.early.platform." + Guid.NewGuid().ToString("N");

        var channel = WhatsAppChannel.Connect(null, null, numberId, "waba-" + numberId,
            PhoneNumber.Create(WhatsAppAttentionJourney.NewPhone()).Value, "Plataforma temprana", false, true,
            WhatsAppChannelSource.Configuration, WhatsAppChannel.PlatformUsageTimeZoneId, nowUtc);
        var outbox = EnqueueTest("whatsapp", "platform-early", nowUtc);
        outbox.MarkSent(nowUtc);
        var chat = PlatformWhatsAppChat.Create(channel.Id, PhoneNumber.Create(WhatsAppAttentionJourney.NewPhone()).Value, nowUtc);
        var reply = PlatformWhatsAppChatMessage.Outbound(chat.Id, WhatsAppChatMessageKind.Text, null, null, "Hola", outbox.Id, null, nowUtc);
        await OutboxPrivacyFixture.TransactionAsync(host.Services, (services, _) =>
        {
            services.GetRequiredService<ISecurityEventRepository>().Add(
                SecurityEvent.ForPlatformSettings(AuditActorKind.System, Guid.Empty, "Test platform channel", nowUtc));
            var db = services.GetRequiredService<ApplicationDbContext>();
            db.AddRange(channel, chat, reply);
            db.OutboxMessages.Add(outbox);
            return Task.CompletedTask;
        }, Ct);

        // Meta avisa que falló por falta de pago (131042) antes de que la cola anote la aceptación.
        using (var response = await WhatsAppAttentionJourney.WebhookAsync(anonymous,
            WhatsAppAttentionJourney.Statuses(numberId, WhatsAppAttentionJourney.Status(wamid, "failed", error: 131042)), Ct))
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await OutboxPrivacyFixture.TransactionAsync(host.Services, (services, ct) => services.GetServices<IOutboxDeliveryObserver>()
            .Single(observer => observer.Key == "whatsapp")
            .RecordAcceptedAsync(outbox.Id, OutboxDeliveryReceipt.Accepted(wamid, numberId, "Text"), nowUtc, ct), Ct);

        await using var scope = host.Services.CreateAsyncScope();
        var saved = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<PlatformWhatsAppChatMessage>().AsNoTracking()
            .SingleAsync(message => message.Id == reply.Id, Ct);
        Assert.Equal((WhatsAppChatMessageStatus.Failed, WhatsAppSendFailures.PaymentRequired), (saved.Status, saved.FailureReason));
    }

    [Fact]
    public async Task Delivered_and_read_of_the_same_message_at_once_on_two_copies_leave_it_read()
    {
        await using var host = WhatsAppAttentionJourney.Host(fixture.Factory, new FakeGraph());
        var sent = await SendBroadcastAsync(host);
        var read = sent.Status(WhatsAppMessageStatus.Read, 2);
        var delivered = sent.Status(WhatsAppMessageStatus.Delivered, 1);

        // Dos copias del procesador anotan «leído» y «entregado» a la vez. «Entregado» carga el mensaje mientras «leído» todavía
        // no confirmó, y guarda después: sin el lock del mensaje pisaría «leído».
        var readApplied = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var deliveredLoaded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var readCommitted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var readCopy = Task.Run(async () =>
        {
            await InOrganizationAsync(host, sent.TenantId, async (services, ct) =>
            {
                await services.GetRequiredService<WhatsAppDeliveryStatusWriter>().RecordOrganizationAsync(read, ct);
                readApplied.SetResult();
                // Sigue cuando la otra copia cargó el mensaje o cuando quedó esperando el lock del mensaje.
                using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
                await Task.WhenAny(deliveredLoaded.Task, WaitForLockAsync(AdvisoryLock, stop.Token));
                await stop.CancelAsync();
            });
            readCommitted.SetResult();
        }, Ct);
        await readApplied.Task.WaitAsync(TimeSpan.FromSeconds(30), Ct);
        var deliveredCopy = Task.Run(() => InOrganizationAsync(host, sent.TenantId, async (services, ct) =>
        {
            await services.GetRequiredService<WhatsAppDeliveryStatusWriter>().RecordOrganizationAsync(delivered, ct);
            deliveredLoaded.TrySetResult();
            await readCommitted.Task.WaitAsync(ct);
        }), Ct);
        await Task.WhenAll(readCopy, deliveredCopy).WaitAsync(TimeSpan.FromSeconds(60), Ct);

        Assert.Equal((WhatsAppChatMessageStatus.Read, WhatsAppRecipientStatus.Read), await StatusesAsync(host, sent));
    }

    [Theory]
    [InlineData(false, WhatsAppRecipientStatus.Replied)]
    [InlineData(true, WhatsAppRecipientStatus.Unsubscribed)]
    public async Task A_reply_or_unsubscribe_confirmed_while_a_delivery_is_recorded_is_not_overwritten(bool unsubscribe,
        WhatsAppRecipientStatus expected)
    {
        await using var host = WhatsAppAttentionJourney.Host(fixture.Factory, new FakeGraph());
        var sent = await SendBroadcastAsync(host);
        var delivered = sent.Status(WhatsAppMessageStatus.Delivered, 1);

        // Una copia anota «entregado» y, antes de que confirme, otra anota la respuesta o la baja del contacto (la entrada no toma
        // el lock del mensaje) y confirma. Sin el lock del destinatario, «entregado» guardaría encima de lo ya confirmado.
        var deliveredLoaded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var inboundCommitted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var deliveryCopy = Task.Run(() => InOrganizationAsync(host, sent.TenantId, async (services, ct) =>
        {
            await services.GetRequiredService<WhatsAppDeliveryStatusWriter>().RecordOrganizationAsync(delivered, ct);
            deliveredLoaded.SetResult();
            // Sigue cuando la otra copia confirmó o cuando quedó esperando la fila del destinatario.
            using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
            await Task.WhenAny(inboundCommitted.Task, WaitForLockAsync(RowLock, stop.Token));
            await stop.CancelAsync();
        }), Ct);
        await deliveredLoaded.Task.WaitAsync(TimeSpan.FromSeconds(30), Ct);
        var inboundCopy = Task.Run(async () =>
        {
            await InOrganizationAsync(host, sent.TenantId, async (services, ct) =>
            {
                var customer = await services.GetRequiredService<IWhatsAppCustomerRepository>().GetByWaIdForUpdateAsync(sent.CustomerPhone, ct);
                await services.GetRequiredService<WhatsAppBroadcastRecipientWriter>()
                    .RecordInboundAsync(customer!, unsubscribe, sent.NowUtc.AddMinutes(1), ct);
            });
            inboundCommitted.SetResult();
        }, Ct);
        await Task.WhenAll(deliveryCopy, inboundCopy).WaitAsync(TimeSpan.FromSeconds(60), Ct);

        Assert.Equal((WhatsAppChatMessageStatus.Delivered, expected), await StatusesAsync(host, sent));
    }

    [Theory]
    [InlineData(false, WhatsAppRecipientStatus.Replied)]
    [InlineData(true, WhatsAppRecipientStatus.Unsubscribed)]
    public async Task A_reply_or_unsubscribe_confirmed_while_outbox_retention_consolidates_is_not_overwritten(bool unsubscribe,
        WhatsAppRecipientStatus expected)
    {
        await using var host = WhatsAppAttentionJourney.Host(fixture.Factory, new FakeGraph());
        var sent = await SendBroadcastAsync(host);
        await OutboxPrivacyFixture.TransactionAsync(host.Services, (services, _) =>
        {
            services.GetRequiredService<IWhatsAppMessageRepository>().Add(sent.Status(WhatsAppMessageStatus.Delivered, 1));
            return Task.CompletedTask;
        }, Ct);
        var batch = new[] { new OutboxRetentionItem(sent.OutboxId, "whatsapp", OutboxStatus.Sent, null, sent.TenantId, sent.NowUtc) };

        // La retención consolida «entregado» desde identity."WhatsAppMessages" y, antes de confirmar, una entrada anota la respuesta o
        // la baja y confirma. Sin FOR UPDATE en ListByOutboxMessagesAsync, la retención guarda encima de lo ya confirmado (KAN-307).
        var retentionLoaded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var inboundCommitted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var retentionCopy = Task.Run(() => InOrganizationAsync(host, sent.TenantId, async (services, ct) =>
        {
            await services.GetRequiredService<WhatsAppOutboxRetentionWriter>().ConsolidateOrganizationOutboxAsync(batch, ct);
            retentionLoaded.SetResult();
            using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
            await Task.WhenAny(inboundCommitted.Task, WaitForLockAsync(RowLock, stop.Token));
            await stop.CancelAsync();
        }), Ct);
        await retentionLoaded.Task.WaitAsync(TimeSpan.FromSeconds(30), Ct);
        var inboundCopy = Task.Run(async () =>
        {
            await InOrganizationAsync(host, sent.TenantId, async (services, ct) =>
            {
                var customer = await services.GetRequiredService<IWhatsAppCustomerRepository>().GetByWaIdForUpdateAsync(sent.CustomerPhone, ct);
                await services.GetRequiredService<WhatsAppBroadcastRecipientWriter>()
                    .RecordInboundAsync(customer!, unsubscribe, sent.NowUtc.AddMinutes(1), ct);
            });
            inboundCommitted.SetResult();
        }, Ct);
        await Task.WhenAll(retentionCopy, inboundCopy).WaitAsync(TimeSpan.FromSeconds(60), Ct);

        Assert.Equal((WhatsAppChatMessageStatus.Delivered, expected), await StatusesAsync(host, sent));
    }

    /// <summary>Un mensaje de una difusión que salió por la cola: el chat y el destinatario lo tienen como enviado.</summary>
    private sealed record SentBroadcast(Guid TenantId, string NumberId, Guid ChannelId, string Wamid, Guid OutboxId, string CustomerPhone,
        Guid MessageId, Guid RecipientId, DateTime NowUtc)
    {
        internal WhatsAppMessage Status(WhatsAppMessageStatus status, int afterSeconds) =>
            WhatsAppMessage.DeliveryStatus(NumberId, Wamid, OutboxId, ChannelId, status, NowUtc.AddSeconds(afterSeconds), NowUtc);
    }

    private async Task<SentBroadcast> SendBroadcastAsync(WebApplicationFactory<Program> host)
    {
        using var client = WhatsAppAttentionJourney.Client(host);
        var (owner, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(fixture.Factory, host, client, Ct);
        var numberId = WhatsAppAttentionJourney.NewNumberId();
        (await WhatsAppAttentionJourney.ConnectAsync(client, numberId, Ct)).Dispose();
        var nowUtc = host.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var wamid = "wamid.race." + Guid.NewGuid().ToString("N");
        var outbox = EnqueueTest("whatsapp", "race", nowUtc, tenantId: tenantId);
        outbox.MarkSent(nowUtc);
        await OutboxPrivacyFixture.TransactionAsync(host.Services, (services, _) =>
        {
            services.GetRequiredService<ApplicationDbContext>().OutboxMessages.Add(outbox);
            return Task.CompletedTask;
        }, Ct);
        var phone = PhoneNumber.Create(WhatsAppAttentionJourney.NewPhone()).Value;
        Guid channelId = Guid.Empty, messageId = Guid.Empty, recipientId = Guid.Empty;
        await InOrganizationAsync(host, tenantId, async (services, ct) =>
        {
            var db = services.GetRequiredService<ApplicationDbContext>();
            var channel = await db.Set<WhatsAppChannel>().SingleAsync(value => value.PhoneNumberId == numberId, ct);
            channelId = channel.Id;
            var customer = WhatsAppCustomer.Create(phone, nowUtc);
            var chat = WhatsAppChat.ForCustomer(channel.Id, phone, customer.Id, nowUtc);
            var message = WhatsAppChatMessage.Outbound(chat.Id, WhatsAppChatMessageKind.Template, owner.UserId, "Dueña", "Promo", outbox.Id,
                null, nowUtc);
            message.ApplyDelivery(WhatsAppChatMessageStatus.Sent, wamid, null);
            var broadcast = WhatsAppBroadcast.Create("Carrera", Guid.NewGuid(), "Plantilla", [], WhatsAppAudienceKind.AllAccepting, null, null, 1,
                new Money(0.1m, CurrencyCode.Create("USD").Value));
            var recipient = WhatsAppBroadcastRecipient.Create(broadcast.Id, customer.Id, phone, nowUtc);
            recipient.MarkSent(outbox.Id, nowUtc);
            (messageId, recipientId) = (message.Id, recipient.Id);
            db.AddRange(customer, chat, message, broadcast, recipient);
        });
        return new SentBroadcast(tenantId, numberId, channelId, wamid, outbox.Id, phone.Value, messageId, recipientId, nowUtc);
    }

    private static async Task<(WhatsAppChatMessageStatus Message, WhatsAppRecipientStatus Recipient)> StatusesAsync(
        WebApplicationFactory<Program> host, SentBroadcast sent)
    {
        (WhatsAppChatMessageStatus, WhatsAppRecipientStatus) statuses = default;
        await InOrganizationAsync(host, sent.TenantId, async (services, ct) =>
        {
            var db = services.GetRequiredService<ApplicationDbContext>();
            var message = await db.Set<WhatsAppChatMessage>().AsNoTracking().SingleAsync(value => value.Id == sent.MessageId, ct);
            var recipient = await db.Set<WhatsAppBroadcastRecipient>().AsNoTracking().SingleAsync(value => value.Id == sent.RecipientId, ct);
            statuses = (message.Status, recipient.Status);
        });
        return statuses;
    }

    private static async Task InOrganizationAsync(WebApplicationFactory<Program> host, Guid organizationId,
        Func<IServiceProvider, CancellationToken, Task> work)
    {
        await using var scope = host.Services.CreateAsyncScope();
        using var tenantScope = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(organizationId);
        var result = await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            await work(scope.ServiceProvider, ct);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(result.IsSuccess);
    }

    /// <summary>Lo que espera una transacción: un lock consultivo, o la fila que otra tiene tomada (<c>FOR UPDATE</c>).</summary>
    private static readonly string[] AdvisoryLock = ["advisory"], RowLock = ["transactionid", "tuple"];

    /// <summary>Vuelve cuando una transacción de la base de la prueba queda esperando uno de esos locks, o al cancelarla.</summary>
    private async Task WaitForLockAsync(string[] waitEvents, CancellationToken ct)
    {
        try
        {
            await using var connection = new NpgsqlConnection(fixture.Factory.BootstrapConnectionString);
            await connection.OpenAsync(ct);
            while (true)
            {
                await using var command = new NpgsqlCommand("""
                    SELECT EXISTS (SELECT FROM pg_stat_activity WHERE datname = @database AND wait_event_type = 'Lock' AND wait_event = ANY(@events))
                    """, connection);
                command.Parameters.AddWithValue("database", fixture.Factory.DatabaseName);
                command.Parameters.AddWithValue("events", waitEvents);
                if ((bool)(await command.ExecuteScalarAsync(ct))!) return;
                await Task.Delay(10, ct);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
        }
    }

    [Fact]
    public async Task Live_delivery_webhooks_propagate_delivered_and_read_and_allow_subsequent_reply()
    {
        await fixture.Factory.Services.SeedDatabaseAsync(Ct);
        var graph = new FakeGraph();
        await using var host = WhatsAppAttentionJourney.Host(fixture.Factory, graph);
        using var client = WhatsAppAttentionJourney.Client(host);

        var (owner, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(fixture.Factory, host, client, Ct);
        var numberId = WhatsAppAttentionJourney.NewNumberId();
        (await WhatsAppAttentionJourney.ConnectAsync(client, numberId, Ct)).Dispose();

        var customerPhone = WhatsAppAttentionJourney.NewPhone();
        using var anonymous = WhatsAppAttentionJourney.Client(host);
        await WhatsAppAttentionJourney.ReceiveAsync(host, anonymous, numberId, customerPhone, "Hola", Ct);
        var inboundDrain = host.Services.GetRequiredService<IWhatsAppInboundDrain>();

        var nowUtc = host.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var chatWamid = "wamid.live.chat." + Guid.NewGuid().ToString("N");
        var bcastWamid = "wamid.live.bcast." + Guid.NewGuid().ToString("N");
        var chatOutboxId = Guid.NewGuid();
        var bcastOutboxId = Guid.NewGuid();
        Guid chatMsgId = Guid.Empty;
        Guid broadcastRecipientId = Guid.Empty;

        await OutboxPrivacyFixture.TransactionAsync(host.Services, (services, _) =>
        {
            var db = services.GetRequiredService<ApplicationDbContext>();
            var cOb = EnqueueTest("whatsapp", "c", nowUtc, tenantId: tenantId);
            var bOb = EnqueueTest("whatsapp", "b", nowUtc, tenantId: tenantId);
            cOb.MarkSent(nowUtc);
            bOb.MarkSent(nowUtc);
            chatOutboxId = cOb.Id;
            bcastOutboxId = bOb.Id;
            db.OutboxMessages.AddRange(cOb, bOb);
            return Task.CompletedTask;
        }, Ct);

        await using (var scope = host.Services.CreateAsyncScope())
        {
            using var tenantScope = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            {
                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var channel = await db.Set<WhatsAppChannel>().SingleAsync(c => c.PhoneNumberId == numberId, ct);
                var customer = await db.Set<WhatsAppCustomer>().SingleAsync(c => c.TenantId == tenantId, ct);
                var chat = await db.Set<WhatsAppChat>().SingleAsync(c => c.TenantId == tenantId && c.ChannelId == channel.Id, ct);
                var chatMsg = WhatsAppChatMessage.Outbound(chat.Id, WhatsAppChatMessageKind.Text, owner.UserId,
                    "Dueña", "Vivo", chatOutboxId, null, nowUtc);
                chatMsgId = chatMsg.Id;
                var broadcast = WhatsAppBroadcast.Create("En vivo", Guid.NewGuid(), "Plantilla", [],
                    WhatsAppAudienceKind.AllAccepting, null, null, 1, new Money(0.1m, CurrencyCode.Create("USD").Value));
                var recipient = WhatsAppBroadcastRecipient.Create(broadcast.Id, customer.Id,
                    PhoneNumber.Create(customerPhone).Value, nowUtc);
                recipient.MarkSent(bcastOutboxId, nowUtc);
                broadcastRecipientId = recipient.Id;
                db.AddRange(chatMsg, broadcast, recipient);
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
        }

        // Registra aceptación real con el observador del outbox.
        await OutboxPrivacyFixture.TransactionAsync(host.Services, async (services, ct) =>
        {
            var observer = services.GetServices<IOutboxDeliveryObserver>().Single(value => value.Key == "whatsapp");
            await observer.RecordAcceptedAsync(chatOutboxId, OutboxDeliveryReceipt.Accepted(chatWamid, numberId, "Text"), nowUtc, ct);
            await observer.RecordAcceptedAsync(bcastOutboxId, OutboxDeliveryReceipt.Accepted(bcastWamid, numberId, "Template"), nowUtc, ct);
        }, Ct);

        // Webhook delivered -> procesa cola -> DB refleja Delivered.
        using (var delivered = await WhatsAppAttentionJourney.WebhookAsync(anonymous,
            WhatsAppAttentionJourney.Statuses(numberId,
                WhatsAppAttentionJourney.Status(chatWamid, "delivered"),
                WhatsAppAttentionJourney.Status(bcastWamid, "delivered")), Ct))
            Assert.Equal(HttpStatusCode.OK, delivered.StatusCode);
        await inboundDrain.ProcessPendingAsync(Ct);

        await using (var check = host.Services.CreateAsyncScope())
        {
            using var tenantScope = check.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
            var db = check.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.Equal(WhatsAppChatMessageStatus.Delivered,
                (await db.Set<WhatsAppChatMessage>().AsNoTracking().SingleAsync(m => m.Id == chatMsgId, Ct)).Status);
            Assert.Equal(WhatsAppRecipientStatus.Delivered,
                (await db.Set<WhatsAppBroadcastRecipient>().AsNoTracking().SingleAsync(r => r.Id == broadcastRecipientId, Ct)).Status);
        }

        // Webhook read -> procesa cola -> DB refleja Read.
        using (var read = await WhatsAppAttentionJourney.WebhookAsync(anonymous,
            WhatsAppAttentionJourney.Statuses(numberId,
                WhatsAppAttentionJourney.Status(chatWamid, "read"),
                WhatsAppAttentionJourney.Status(bcastWamid, "read")), Ct))
            Assert.Equal(HttpStatusCode.OK, read.StatusCode);
        await inboundDrain.ProcessPendingAsync(Ct);

        await using (var check = host.Services.CreateAsyncScope())
        {
            using var tenantScope = check.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
            var db = check.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.Equal(WhatsAppChatMessageStatus.Read,
                (await db.Set<WhatsAppChatMessage>().AsNoTracking().SingleAsync(m => m.Id == chatMsgId, Ct)).Status);
            Assert.Equal(WhatsAppRecipientStatus.Read,
                (await db.Set<WhatsAppBroadcastRecipient>().AsNoTracking().SingleAsync(r => r.Id == broadcastRecipientId, Ct)).Status);
        }

        // Si el cliente responde después de Read, FindLatestSentAsync lo encuentra y MarkReplied lo marca Replied.
        await WhatsAppAttentionJourney.ReceiveAsync(host, anonymous, numberId, customerPhone, "¡Gracias!", Ct);
        await inboundDrain.ProcessPendingAsync(Ct);

        await using (var checkReply = host.Services.CreateAsyncScope())
        {
            using var tenantScope = checkReply.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
            var db = checkReply.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.Equal(WhatsAppRecipientStatus.Replied,
                (await db.Set<WhatsAppBroadcastRecipient>().AsNoTracking().SingleAsync(r => r.Id == broadcastRecipientId, Ct)).Status);
        }
    }

    private static OutboxMessage EnqueueTest(string channel, string payload, DateTime createdAtUtc, Guid? tenantId = null) =>
        OutboxMessage.Enqueue(channel, payload, createdAtUtc, discardAfterUtc: createdAtUtc.AddDays(3650), tenantId: tenantId);
}

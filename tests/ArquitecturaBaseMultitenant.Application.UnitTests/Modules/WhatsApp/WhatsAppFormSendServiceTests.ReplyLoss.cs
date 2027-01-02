using ArquitecturaBaseMultitenant.Application.Configuration.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Caching;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Features;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.Tenancy;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.ReferenceData;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.WhatsApp;

public sealed partial class WhatsAppFormSendServiceTests
{
    [Fact]
    public async Task Lost_flow_resends_each_eligible_attachment_once_with_a_system_author()
    {
        var harness = new Harness();
        var (service, signal) = PrepareLoss(harness, () => false);
        var first = AddSession(harness, StructuredQuestionType.Photo, harness.NowUtc.AddSeconds(-20));
        var second = AddSession(harness, StructuredQuestionType.Document, harness.NowUtc.AddSeconds(-15));
        var afterLoss = AddSession(harness, StructuredQuestionType.Document, harness.NowUtc.AddSeconds(-2));
        var text = AddSession(harness, StructuredQuestionType.ShortText, harness.NowUtc.AddSeconds(-30));
        var wrongPerson = AddSession(harness, StructuredQuestionType.Photo, harness.NowUtc.AddSeconds(-30), Guid.NewGuid());
        var retired = AddSession(harness, StructuredQuestionType.Photo, harness.NowUtc.AddSeconds(-30));
        harness.FormSource.Resendable.Remove(retired.VersionId);
        var receiving = AddSession(harness, StructuredQuestionType.Photo, harness.NowUtc.AddSeconds(-30));
        receiving.BeginReceiving(Guid.NewGuid(), 1);
        harness.ConversationReader.HasPendingOutbound = true;

        Assert.True((await service.ConsumeAsync(signal, Ct)).IsSuccess);
        Assert.True((await service.ConsumeAsync(signal, Ct)).IsSuccess);

        Assert.Collection(harness.Sessions.Added,
            session => Assert.Equal(session.Id, first.ReplacedBySessionId),
            session => Assert.Equal(session.Id, second.ReplacedBySessionId));
        Assert.All(new[] { afterLoss, text, wrongPerson, retired, receiving }, session => Assert.Null(session.ReplacedBySessionId));
        Assert.All(harness.Chats.AddedMessages, message =>
        {
            Assert.Null(message.AuthorUserId);
            Assert.Null(message.AuthorName);
            Assert.Contains("Completalo de nuevo, por favor", message.Text);
        });
        Assert.Equal(2, harness.Outbox.Enqueued.Count);
    }

    [Theory]
    [InlineData("aceptado")]
    [InlineData("sin-acceso")]
    [InlineData("tomado")]
    [InlineData("fuera-de-ventana")]
    [InlineData("otra-organizacion")]
    [InlineData("otro-canal")]
    [InlineData("suspendida")]
    public async Task Lost_flow_skips_when_current_routing_or_permissions_do_not_allow_it(string reason)
    {
        var harness = new Harness();
        var (service, signal) = PrepareLoss(harness, () => reason == "aceptado",
            reason == "otra-organizacion" ? Guid.NewGuid() : harness.TenantId,
            reason == "otro-canal" ? Guid.NewGuid() : harness.Channel.Id,
            reason == "suspendida" ? TenantStatus.Suspended : TenantStatus.Active);
        var original = AddSession(harness, StructuredQuestionType.Photo, harness.NowUtc.AddSeconds(-20));
        if (reason == "aceptado") harness.Fixture.TimeProvider.Advance(TimeSpan.FromSeconds(30));
        if (reason == "sin-acceso") harness.Users.Active.Clear();
        if (reason == "tomado") Assert.True(harness.CustomerChat.Take(Guid.NewGuid(), harness.NowUtc).IsSuccess);
        if (reason == "fuera-de-ventana") harness.Fixture.TimeProvider.Advance(TimeSpan.FromHours(24));

        Assert.True((await service.ConsumeAsync(signal, Ct)).IsSuccess);

        Assert.Null(original.ReplacedBySessionId);
        Assert.Empty(harness.Outbox.Enqueued);
    }

    [Fact]
    public async Task Lost_flow_advances_in_short_tranches_each_in_its_own_transaction()
    {
        // KAN-704: con muchas sesiones abiertas, cada vuelta revisa un tramo, suelta los locks y encola la continuación.
        var harness = new Harness();
        var continuations = new Queue<ResendLostFlowReply>();
        var (service, signal) = PrepareLoss(harness, () => false, continuations: continuations);
        var oldest = AddSession(harness, StructuredQuestionType.Photo, harness.NowUtc.AddSeconds(-45));
        foreach (var _ in Enumerable.Range(0, 120))
            AddSession(harness, StructuredQuestionType.ShortText, harness.NowUtc.AddSeconds(-30));
        var newest = AddSession(harness, StructuredQuestionType.Document, harness.NowUtc.AddSeconds(-15));

        var tranches = 0;
        for (var next = signal; next is not null; next = continuations.TryDequeue(out var queued) ? queued : null)
        {
            var readsBefore = harness.Chats.LockedChatReads;
            Assert.True((await service.ConsumeAsync(next, Ct)).IsSuccess);
            Assert.True(harness.Chats.LockedChatReads - readsBefore <= 1);
            tranches++;
        }

        Assert.Equal(3, tranches);
        Assert.Collection(harness.Sessions.Added,
            session => Assert.Equal(session.Id, oldest.ReplacedBySessionId),
            session => Assert.Equal(session.Id, newest.ReplacedBySessionId));
    }

    [Fact]
    public async Task Lost_reply_schedules_only_an_existing_contact_and_waits_for_delivery_and_confirmation()
    {
        var harness = new Harness();
        var contact = WhatsAppContact.Create(PhoneNumber.Create(harness.CustomerChat.WaId).Value, harness.NowUtc);
        var contacts = InterfaceStub.Of<IWhatsAppContactRepository>(new()
        {
            [nameof(IWhatsAppContactRepository.GetAsync)] = args =>
                Task.FromResult<WhatsAppContact?>(Equals(args[0], contact.WaId) ? contact : null),
        });
        var envelopes = new List<(ResendLostFlowReply Signal, TimeSpan Delay)>();
        var queue = InterfaceStub.Of<IMessageQueue>(new()
        {
            [nameof(IMessageQueue.SendAsync)] = args =>
            {
                envelopes.Add((Assert.IsType<ResendLostFlowReply>(args[0]), Assert.IsType<TimeSpan>(args[1])));
                return Task.CompletedTask;
            },
        });
        var options = new OutboxOptions
        {
            DeliveryTimeoutSeconds = 7,
            CompletionTimeoutSeconds = 5,
            Channels = { ["whatsapp"] = new OutboxChannelOptions { DeliveryTimeoutSeconds = 23 } },
        };
        var writer = new WhatsAppFlowReplyLossWriter(contacts, ModuleOf(harness, new FakeTenantContext()), queue, Options.Create(options));
        var status = new WhatsAppWebhookStatus(harness.Channel.PhoneNumberId, "test-loss", WhatsAppMessageStatus.Failed, harness.NowUtc,
            null, null, WhatsAppWebhookStatus.MediaNotDownloadedError, contact.WaId);
        Assert.Equal(contact.Id, await writer.FindContactIdAsync(status, harness.Channel, Ct));
        Assert.Null(await writer.FindContactIdAsync(status with { RecipientWaId = "+5491155552223" }, harness.Channel, Ct));

        var receiptId = Guid.NewGuid();
        await writer.ScheduleAsync(harness.TenantId, receiptId, Ct);

        var envelope = Assert.Single(envelopes);
        Assert.Equal(new ResendLostFlowReply(harness.TenantId, receiptId), envelope.Signal);
        Assert.Equal(TimeSpan.FromSeconds(29), envelope.Delay);
    }

    private static (WhatsAppFlowReplyLossService Service, ResendLostFlowReply Signal) PrepareLoss(
        Harness harness, Func<bool> accepted, Guid? signalTenant = null, Guid? channelId = null,
        TenantStatus tenantStatus = TenantStatus.Active, Queue<ResendLostFlowReply>? continuations = null)
    {
        var queue = InterfaceStub.Of<IMessageQueue>(new()
        {
            [nameof(IMessageQueue.SendAsync)] = args =>
            {
                continuations?.Enqueue(Assert.IsType<ResendLostFlowReply>(args[0]));
                return Task.CompletedTask;
            },
        });
        var tenant = new FakeTenantContext { TenantId = harness.TenantId };
        var receipt = WhatsAppMessage.Create(harness.Channel.PhoneNumberId, "test-loss", "failed",
            WhatsAppMessageDirection.Outbound, WhatsAppMessageKind.Delivery, WhatsAppMessageStatus.Failed,
            harness.NowUtc.AddSeconds(-5), harness.NowUtc, contactId: Guid.NewGuid(), channelId: channelId ?? harness.Channel.Id);
        var acceptedAtUtc = receipt.ReceivedAtUtc.AddSeconds(3);
        var ownDelivery = WhatsAppMessage.Create(receipt.PhoneNumberId, receipt.Wamid, "accepted",
            WhatsAppMessageDirection.Outbound, WhatsAppMessageKind.Interactive, WhatsAppMessageStatus.Sent,
            acceptedAtUtc, acceptedAtUtc, outboxMessageId: Guid.NewGuid());
        var messages = InterfaceStub.Of<IWhatsAppMessageRepository>(new()
        {
            [nameof(IWhatsAppMessageRepository.GetForUpdateAsync)] = _ => Task.FromResult<WhatsAppMessage?>(receipt),
            [nameof(IWhatsAppMessageRepository.LockStreamAsync)] = _ => Task.CompletedTask,
            [nameof(IWhatsAppMessageRepository.GetEventAsync)] = args =>
                Task.FromResult<WhatsAppMessage?>(accepted() && Equals(args[2], "accepted") ? ownDelivery : null),
            [nameof(IWhatsAppMessageRepository.GetProcessingHintAsync)] = _ => Task.FromResult<WhatsAppInboundHint?>(
                new WhatsAppInboundHint(receipt.Id, harness.CustomerChat.WaId, null, null)),
        });
        var tenants = InterfaceStub.Of<ITenantReader>(new()
        {
            [nameof(ITenantReader.FindByIdAsync)] = _ =>
                Task.FromResult<TenantRow?>(new TenantRow(harness.TenantId, TenantKind.Business, tenantStatus, "Organización de prueba")),
        });
        var reader = new WhatsAppFlowLossReceiptResolver(messages, harness.Channels, tenant, tenants, ModuleOf(harness, tenant));
        var service = new WhatsAppFlowReplyLossService(reader, harness.Sessions, harness.Chats, harness.FormSource,
            harness.Bindings, harness.Issuer, new JsonReferenceDataCatalog(), queue, harness.UnitOfWork, harness.Fixture.TimeProvider,
            NullLogger<WhatsAppFlowReplyLossService>.Instance);
        return (service, new ResendLostFlowReply(signalTenant ?? harness.TenantId, receipt.Id));
    }

    private static WhatsAppModulePolicy ModuleOf(Harness harness, FakeTenantContext tenant)
    {
        var features = InterfaceStub.Of<ITenantFeatureCache>(new()
        {
            [nameof(ITenantFeatureCache.ListAsync)] = _ => Task.FromResult<IReadOnlyList<TenantFeatureRow>>(
                [new(WhatsAppFeature.Key, true, TenantFeatureSource.Manual, null, 0)]),
        });
        var catalog = InterfaceStub.Of<IFeatureCatalog>(new()
        {
            ["get_All"] = _ => new WhatsAppFeatureDefinitionContributor().Definitions,
        });
        return new WhatsAppModulePolicy(features, InterfaceStub.Of<ITenantFeatureReader>([]), catalog, tenant, harness.Fixture.TimeProvider,
            InterfaceStub.Of<IFeatureEmergencySwitch>(new() { [nameof(IFeatureEmergencySwitch.IsDisabled)] = _ => false }));
    }

    private static WhatsAppFlowSession AddSession(Harness harness, StructuredQuestionType type, DateTime sentAtUtc, Guid? sender = null)
    {
        var versionId = Guid.NewGuid();
        var fieldId = Guid.NewGuid();
        var version = SampleVersion(Guid.NewGuid(), versionId, "Entrega de prueba", fieldId) with
        {
            Questions = [new StructuredFormQuestion(fieldId, type, "Prueba", null, true, null, null, null, null, null, null, [])],
        };
        harness.FormSource.Resendable[versionId] = new StructuredSendableForm(version,
            new Dictionary<Guid, IReadOnlyList<StructuredOfferedOption>>(), []);
        var binding = new WhatsAppFlowBindingRow(Guid.NewGuid(), Guid.NewGuid(), versionId, harness.Channel.WabaId, "99112233",
            "Entrega · v1", WhatsAppFlowPublicationStep.Verify, WhatsAppFlowBindingState.Published, WhatsAppFlowLimits.Profile,
            new string('a', 64), """{"profile":"flow-static-7.3-r10","fields":[]}""", null);
        harness.Bindings.Rows.Add(binding);
        var session = WhatsAppFlowSession.CreateForCustomer(harness.CustomerChat.Id, harness.CustomerId, sender ?? harness.OperatorUserId,
            versionId, 1, binding.Id, version.Name, "es-AR", new string('f', 64), sentAtUtc, sentAtUtc.AddHours(48), null, null);
        harness.Sessions.Existing.Add(session);
        return session;
    }
}

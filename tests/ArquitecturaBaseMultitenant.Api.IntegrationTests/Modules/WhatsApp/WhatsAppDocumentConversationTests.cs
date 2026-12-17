using ArquitecturaBaseMultitenant.Api.IntegrationTests.Messaging;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

[Collection(ManualJobsGroup.Name)]
public sealed class WhatsAppDocumentConversationTests(ManualJobsFixture fixture)
{
    [Fact]
    public async Task Reclassification_can_resolve_its_conversation_when_the_original_chat_file_is_gone()
    {
        var ct = TestContext.Current.CancellationToken;
        var (_, _, customer, chat) = await PrepareAsync(ct);
        await using var foreign = fixture.Factory.Services.CreateAsyncScope();
        using var foreignTenant = foreign.ServiceProvider.GetRequiredService<ITenantScope>().Enter(Guid.NewGuid(), TenantKind.Business);
        Assert.Null(await foreign.ServiceProvider.GetRequiredService<IWhatsAppFormDocumentReader>().FindConversationAsync(chat.Id, ct));
        Assert.Null(await foreign.ServiceProvider.GetRequiredService<IStructuredDocumentOriginGuard>()
            .FindCaptureChannelAsync(chat.Id, null, StructuredRecipient.Contact(customer.Id), ct));
    }

    [Fact]
    public async Task A_document_delivered_twice_after_a_crash_has_one_receipt_and_one_slow_turn()
    {
        var ct = TestContext.Current.CancellationToken;
        var (tenant, channel, customer, chat) = await PrepareAsync(ct);
        var clock = new FakeTimeProvider(fixture.Factory.Services.GetRequiredService<TimeProvider>().GetUtcNow());
        var probe = new DocumentProbe(clock, channel.Id, customer.Id);
        await using var host = fixture.Factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<IWhatsAppFormDocumentReader>(probe);
            services.AddSingleton<IWhatsAppConversationAuthoringService>(probe);
            services.AddSingleton<IWhatsAppDocumentCaseService>(probe);
            services.AddSingleton<IStructuredDocumentSink>(probe);
        }));
        var message = new PrepareWhatsAppFormDocument(tenant.Id, chat.Id, Guid.NewGuid());
        // Dos avisos distintos del mismo origen, cada uno con una reentrega de RabbitMQ.
        await ExpiredDispatch.DeliverAsync(fixture.Factory, host.Services, message, ct, clock: clock);
        await ExpiredDispatch.DeliverAsync(fixture.Factory, host.Services, message, ct, clock: clock);
        Assert.Equal((1, 1, 1), (probe.Authoring, probe.Cases, probe.Receipts));
    }

    private async Task<(Tenant, WhatsAppChannel, WhatsAppCustomer, WhatsAppChat)> PrepareAsync(CancellationToken ct)
    {
        var tenant = Tenant.CreateBusiness("Documentos con original vencido", requiresApproval: false);
        Assert.True(tenant.Activate().IsSuccess);
        var nowUtc = new DateTime(2026, 12, 12, 12, 0, 0, DateTimeKind.Utc);
        var number = PhoneNumber.Create("+5491150000202").Value;
        var numberId = Guid.NewGuid().ToString("N");
        var channel = WhatsAppChannel.Connect(tenant.Id, null, numberId, numberId, number, "Documentos", false,
            true, WhatsAppChannelSource.Signup, WhatsAppChannel.PlatformUsageTimeZoneId, nowUtc);
        var customer = WhatsAppCustomer.Create(number, nowUtc);
        var chat = WhatsAppChat.ForCustomer(channel.Id, number, customer.Id, nowUtc);
        await using (var setup = fixture.Factory.Services.CreateAsyncScope())
        {
            var services = setup.ServiceProvider;
            await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
            {
                services.GetRequiredService<ApplicationDbContext>().AddRange(tenant, channel);
                services.GetRequiredService<ISecurityEventRepository>().Add(SecurityEvent.ForTenantFeatures(AuditActorKind.System,
                    Guid.Empty, tenant.Id, "Canal para la prueba de reclasificación", nowUtc));
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, ct);
        }
        await using (var own = fixture.Factory.Services.CreateAsyncScope())
        {
            var services = own.ServiceProvider;
            using var scope = services.GetRequiredService<ITenantScope>().Enter(tenant.Id, TenantKind.Business);
            await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
            {
                var db = services.GetRequiredService<ApplicationDbContext>();
                db.AddRange(customer, chat);
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, ct);
            await WhatsAppAttentionJourney.EnableAsync(fixture.Factory, tenant.Id, ct);
            var reader = services.GetRequiredService<IWhatsAppFormDocumentReader>();
            Assert.Null(await reader.FindAsync(chat.Id, Guid.NewGuid(), ct));
            var linked = await reader.FindConversationAsync(chat.Id, ct);
            Assert.NotNull(linked);
            Assert.Equal(channel.Id, linked.ChannelId);
            Assert.Equal(customer.Id, linked.CustomerId);
            var sender = StructuredRecipient.Contact(customer.Id);
            var origin = services.GetRequiredService<IStructuredDocumentOriginGuard>();
            Assert.Equal(channel.Id, await origin.FindCaptureChannelAsync(chat.Id, null, sender, ct));
            Assert.Null(await origin.FindCaptureChannelAsync(chat.Id, Guid.NewGuid(), sender, ct));
            Assert.Null(await origin.FindCaptureChannelAsync(chat.Id, null, StructuredRecipient.Contact(Guid.NewGuid()), ct));
        }

        return (tenant, channel, customer, chat);
    }

    private sealed class DocumentProbe(FakeTimeProvider clock, Guid channelId, Guid customerId) :
        IWhatsAppFormDocumentReader, IWhatsAppConversationAuthoringService, IWhatsAppDocumentCaseService, IStructuredDocumentSink
    {
        private readonly Guid _file = Guid.NewGuid();
        private Guid? _received;
        public int Authoring { get; private set; }
        public int Cases { get; private set; }
        public int Receipts { get; private set; }

        public Task<WhatsAppFormDocumentRow?> FindAsync(Guid chatId, Guid messageId, CancellationToken ct) =>
            Task.FromResult<WhatsAppFormDocumentRow?>(new(channelId, null, _file, clock.GetUtcNow().UtcDateTime,
                WhatsAppInbox.Customers, customerId, null, "+5491150000202", null, true));

        public Task<bool> TryApplyDocumentAsync(StructuredIncomingDocument incoming, CancellationToken ct)
        {
            Authoring++;
            clock.Advance(TimeSpan.FromSeconds(90));
            ct.ThrowIfCancellationRequested();
            return Task.FromResult(false);
        }

        public Task<Result<bool>> TryApplyAsync(StructuredIncomingDocument incoming, CancellationToken ct)
        {
            Cases++;
            return Task.FromResult(Result.Success(false));
        }

        public Task<bool> HasReceiptAsync(Guid sourceMessageId, CancellationToken ct) => Task.FromResult(_received == sourceMessageId);

        public Task<Result<StructuredDocumentReceipt>> ReceiveAsync(StructuredIncomingDocument document, CancellationToken ct)
        {
            _received = document.MessageId;
            Receipts++;
            return Task.FromResult(Result.Success(new StructuredDocumentReceipt(Guid.NewGuid())));
        }

        public Task<WhatsAppDocumentConversationRow?> FindConversationAsync(Guid chatId, CancellationToken ct) => throw new NotSupportedException();
        public Task<bool> TryApplyTurnAsync(RunWhatsAppAssistantTurn message, WhatsAppPreparedConversationTurn prepared, CancellationToken ct) =>
            throw new NotSupportedException();
    }
}

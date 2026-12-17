using System.Net;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Features;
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

public sealed partial class WhatsAppConversationLinkTests
{
    [Fact]
    public async Task Rule_notice_replays_once_and_copies_only_to_the_current_verified_link()
    {
        await using var host = WhatsAppAttentionJourney.Host(factory, new FakeGraph()).WithFakeCloud();
        using var owner = WhatsAppAttentionJourney.Client(host);
        var (_, organization) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        var sender = WhatsAppAttentionJourney.NewNumberId();
        using var connected = await WhatsAppAttentionJourney.ConnectAsync(owner, sender, Ct);
        Assert.Equal(HttpStatusCode.Created, connected.StatusCode);
        await EnableFormsAndSeedTemplateAsync(host.Services, organization, sender);

        using var customer = WhatsAppAttentionJourney.Client(host);
        var account = await AccountJourney.RegisterAsync(host, customer, Ct);
        var phone = WhatsAppAttentionJourney.NewPhone();
        await VerifyPhoneAsync(account.UserId, phone);
        using var anonymous = WhatsAppAttentionJourney.Client(host);
        await WhatsAppAttentionJourney.ReceiveAsync(host, anonymous, sender, phone, "Esperando respuesta", Ct);
        await ChoiceAsync(host, anonymous, sender, phone, BotButtons.LinkAccount);
        var link = Single(await JsonAsync(await customer.GetAsync("/api/me/whatsapp/conversations", Ct)), null).GetProperty("id").GetGuid();

        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var technical = services.GetRequiredService<ITenantScope>().Enter(organization);
        var database = services.GetRequiredService<ApplicationDbContext>();
        var chat = await database.Set<WhatsAppChat>().AsNoTracking().SingleAsync(row => row.WaId == phone && row.Inbox == WhatsAppInbox.Customers, Ct);
        var notice = new StructuredActionMessage(Guid.NewGuid(), StructuredRecipient.Contact(chat.CustomerId!.Value), "Tu respuesta VIS-000001",
            Notice: new StructuredActionNotice("Visita"));
        var port = services.GetRequiredService<IStructuredRecordActionChannel>();
        Assert.True((await port.GetReachAsync(notice.Recipient, Ct)).HasChat);
        var first = await EnqueueAsync(notice);
        var replay = await EnqueueAsync(notice);
        Assert.True(first.IsSuccess, first.IsFailure ? first.Error.Code : null);
        Assert.Equal(first.Value, replay.Value);
        var sent = await database.OutboxMessages.AsNoTracking().SingleAsync(row => row.Id == first.Value.OutboxMessageId, Ct);
        Assert.Equal(OutboxPriority.Notice, sent.Priority);
        Assert.Equal(organization, sent.TenantId);
        Assert.True(sent.DiscardAfterUtc <= chat.WindowOpenUntilUtc);
        Assert.DoesNotContain(notice.Text, sent.EncryptedPayload, StringComparison.Ordinal);
        var stored = await StoredAsync(notice.Key);
        var shown = await JsonAsync(await owner.GetAsync($"/api/organization/whatsapp/customers/conversations/{chat.Id:D}", Ct));
        var rendered = Assert.Single(shown.GetProperty("messages").GetProperty("items").EnumerateArray(), item => item.GetProperty("id").GetGuid() == stored.Id);
        Assert.Equal("Rule", rendered.GetProperty("formNotice").GetProperty("kind").GetString());
        Assert.Equal("Visita", rendered.GetProperty("formNotice").GetProperty("formName").GetString());
        Assert.Equal(chat.AwaitingReply, (await database.Set<WhatsAppChat>().AsNoTracking().SingleAsync(row => row.Id == chat.Id, Ct)).AwaitingReply);
        // KAN-705: el aviso espera su copia en su fila, con un solo turno de la organización; el sobre por ítem de la
        // versión anterior, si llega igual, no lo copia dos veces.
        Assert.NotNull(stored.NextAttemptAtUtc);
        var noticeTurns = new OrganizationTurnEnvelopes("whatsapp", "whatsapp.copy-form-action-notices");
        // Si se saltea la última fila bloqueada, la reentrega tiene que conservar el mismo turno.
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        limit.CancelAfter(TimeSpan.FromSeconds(30));
        var held = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async token =>
        {
            var repository = services.GetRequiredService<Application.Modules.WhatsApp.Interfaces.Persistence.IWhatsAppChatRepository>();
            Assert.NotNull(await repository.GetMessageForUpdateAsync(stored.Id, token));
            var actual = Assert.Single(await noticeTurns.QueuedAsync(host, organization, token));
            var id = Assert.IsType<Guid>(actual.TurnId);
            await Assert.ThrowsAsync<InvalidOperationException>(() => OrganizationTurnEnvelopes.RunAsync(
                host, organization, new CopyWhatsAppFormActionNotices(organization, id), token));
            Assert.Equal(id, Assert.Single(await noticeTurns.QueuedAsync(host, organization, token)).TurnId);
            return Result.Success();
        }, CommitPolicy.OnSuccess, limit.Token);
        Assert.True(held.IsSuccess);
        Assert.DoesNotContain(notice.Text, await TextsAsync(customer, link));
        Assert.Single(await noticeTurns.QueuedAsync(host, organization, Ct));
        Assert.True((await noticeTurns.RunQueuedAsync(host, organization, id => new CopyWhatsAppFormActionNotices(organization, id), Ct)).IsSuccess);
        // El turno solo ya copió el aviso, antes de que llegue cualquier sobre de la versión anterior.
        Assert.Single(await TextsAsync(customer, link), text => text == notice.Text);
        Assert.Null((await StoredAsync(notice.Key)).NextAttemptAtUtc);
        await Task.WhenAll(CopyAsync(stored.Id), CopyAsync(stored.Id));
        Assert.Single(await TextsAsync(customer, link), text => text == notice.Text);
        Assert.Null((await StoredAsync(notice.Key)).NextAttemptAtUtc);
        Assert.Empty(await noticeTurns.QueuedAsync(host, organization, Ct));

        var later = notice with { Key = Guid.NewGuid(), Text = "Aviso emitido antes del cambio de dueño" };
        var second = await EnqueueAsync(later);
        Assert.True(second.IsSuccess);
        using var next = WhatsAppAttentionJourney.Client(host);
        var nextAccount = await AccountJourney.RegisterAsync(host, next, Ct);
        await MovePhoneAsync(account.UserId, nextAccount.UserId, phone);
        await CopyAsync((await StoredAsync(later.Key)).Id);
        Assert.DoesNotContain(later.Text, await TextsAsync(customer, link));
        var latest = await database.OutboxMessages.AsNoTracking().SingleAsync(row => row.Id == second.Value.OutboxMessageId, Ct);
        var payload = services.GetRequiredService<IPayloadProtector>().Unprotect(latest.EncryptedPayload);
        var denied = await Transport(services).SendWithReceiptAsync(payload, latest.TenantId, Ct);
        Assert.Equal(WhatsAppSendFailures.NotAllowed, denied.SafeCode);

        await CloseWindowAsync(host, organization, phone);
        var closed = await EnqueueAsync(notice with { Key = Guid.NewGuid() });
        Assert.Equal(StructuredActionErrors.WindowClosedCode, closed.Error.Code);

        Task<Result<StructuredActionReceipt>> EnqueueAsync(StructuredActionMessage value) => services.GetRequiredService<IUnitOfWork>()
            .ExecuteInTransactionAsync(token => port.SendAsync(value, token), CommitPolicy.OnSuccess, Ct);

        Task<WhatsAppChatMessage> StoredAsync(Guid key) => database.Set<WhatsAppChatMessage>().AsNoTracking()
            .SingleAsync(row => row.FormActionNoticeId == key, Ct);

        async Task CopyAsync(Guid messageId)
        {
            await using var worker = host.Services.CreateAsyncScope();
            using var tenant = worker.ServiceProvider.GetRequiredService<ITenantScope>().Enter(organization);
            Assert.True((await worker.ServiceProvider.GetRequiredService<IQueuedMessageConsumer<CopyWhatsAppFormActionNotice>>()
                .ConsumeAsync(new CopyWhatsAppFormActionNotice(organization, messageId), Ct)).IsSuccess);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Notice_document_uses_an_uploaded_media_id_and_the_correct_message_component(bool template)
    {
        var nowUtc = DateTime.UnixEpoch.AddYears(50);
        var channel = Guid.NewGuid();
        var organization = Guid.NewGuid();
        var notice = new WhatsAppOutboundFormNotice(Guid.NewGuid(), Guid.NewGuid(), template ? Guid.NewGuid() : null, Guid.NewGuid(), null);
        var message = new WhatsAppOutboundMessage("123456", "+5491134567890", template ? "recibo" : string.Empty, template ? "es_AR" : string.Empty,
            template ? ["VIS-000001"] : [], Body: template ? null : "Visita", ReplyExpiresAtUtc: template ? null : nowUtc,
            ChannelId: channel, OrganizationId: organization, DeliveryExpiresAtUtc: nowUtc, FormNotice: notice);
        message.Validate();
        var payload = JsonSerializer.SerializeToElement(WhatsAppCloudClient.BuildFormDocumentPayload(message, "444444", "VIS-000001.pdf", false));
        if (!template)
        {
            Assert.Equal("document", payload.GetProperty("type").GetString());
            Assert.Equal("444444", payload.GetProperty("document").GetProperty("id").GetString());
            Assert.Equal("Visita", payload.GetProperty("document").GetProperty("caption").GetString());
            return;
        }
        var components = payload.GetProperty("template").GetProperty("components").EnumerateArray().ToArray();
        Assert.Equal("header", components[0].GetProperty("type").GetString());
        var document = components[0].GetProperty("parameters")[0].GetProperty("document");
        Assert.Equal("444444", document.GetProperty("id").GetString());
        Assert.Equal("VIS-000001.pdf", document.GetProperty("filename").GetString());
        Assert.Equal("VIS-000001", components[1].GetProperty("parameters")[0].GetProperty("text").GetString());
    }

    [Fact]
    public async Task Notice_document_loads_only_in_the_outbox_organization_and_sends_with_an_approved_template()
    {
        var upload = new NoticeUploadProbe();
        var fileId = Guid.NewGuid();
        await using var host = WhatsAppAttentionJourney.Host(factory, new FakeGraph(),
            settings: new Dictionary<string, string> { ["Forms:EnableDocumentNotices"] = "true" })
            .WithFakeCloud().WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IWhatsAppMediaClient>();
                services.AddSingleton<IWhatsAppMediaClient>(upload);
                services.RemoveAll<IStructuredFormDocumentSource>();
                services.AddScoped<IStructuredFormDocumentSource>(provider => new NoticeDocumentProbe(upload,
                    provider.GetRequiredService<ITenantContext>(), fileId));
            }));
        using var owner = WhatsAppAttentionJourney.Client(host);
        var (_, organization) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        var sender = WhatsAppAttentionJourney.NewNumberId();
        using var connected = await WhatsAppAttentionJourney.ConnectAsync(owner, sender, Ct);
        Assert.Equal(HttpStatusCode.Created, connected.StatusCode);
        var templateId = await EnableFormsAndSeedTemplateAsync(host.Services, organization, sender);
        using var anonymous = WhatsAppAttentionJourney.Client(host);
        var phone = WhatsAppAttentionJourney.NewPhone();
        await WhatsAppAttentionJourney.ReceiveAsync(host, anonymous, sender, phone, "Necesito un comprobante", Ct);
        await CloseWindowAsync(host, organization, phone);

        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var technical = services.GetRequiredService<ITenantScope>().Enter(organization);
        var database = services.GetRequiredService<ApplicationDbContext>();
        var contactId = await database.Set<WhatsAppCustomer>().AsNoTracking().Where(value => value.WaId == phone).Select(value => value.Id).SingleAsync(Ct);
        var port = services.GetRequiredService<IStructuredRecordActionChannel>();
        Assert.True(Assert.Single(await port.ListTemplatesByIdsAsync([templateId], Ct)).DocumentHeader);
        var intent = new StructuredActionMessage(Guid.NewGuid(), StructuredRecipient.Contact(contactId), "VIS-000001",
            new StructuredActionTemplateInput(templateId, ["VIS-000001"]), new StructuredActionDocument(fileId, "VIS-000001.pdf"));
        var queued = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(token => port.SendAsync(intent, token), CommitPolicy.OnSuccess, Ct);
        Assert.True(queued.IsSuccess, queued.IsFailure ? queued.Error.Code : null);
        var row = await database.OutboxMessages.AsNoTracking().SingleAsync(message => message.Id == queued.Value.OutboxMessageId, Ct);
        var payload = services.GetRequiredService<IPayloadProtector>().Unprotect(row.EncryptedPayload);
        var transport = Transport(services);
        Assert.Equal(OutboxAttemptOutcome.Rejected, (await transport.SendWithReceiptAsync(payload, Guid.NewGuid(), Ct)).Outcome);
        Assert.Equal(0, upload.Calls);
        Assert.Equal(OutboxAttemptOutcome.Accepted, (await transport.SendWithReceiptAsync(payload, row.TenantId, Ct)).Outcome);
        Assert.Equal(organization, upload.Organization);
        Assert.Equal(1, upload.Calls);
    }

    private static IChannelReceiptSender Transport(IServiceProvider services) =>
        Assert.IsAssignableFrom<IChannelReceiptSender>(services.GetServices<IChannelSender>().Single(sender => sender.Key == "whatsapp"));

    private static async Task<Guid> EnableFormsAndSeedTemplateAsync(IServiceProvider root, Guid organization, string sender)
    {
        await using var scope = root.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var technical = services.GetRequiredService<ITenantScope>().Enter(organization);
        var result = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            var time = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
            var db = services.GetRequiredService<ApplicationDbContext>();
            services.GetRequiredService<ITenantFeatureRepository>().Add(TenantFeature.Create(organization, "forms", true, TenantFeatureSource.Manual, null).Value);
            services.GetRequiredService<ISecurityEventRepository>().Add(SecurityEvent.ForTenantFeatures(AuditActorKind.System, Guid.Empty,
                organization, "Habilitar Formularios en fixture", time));
            var template = WhatsAppTemplate.Create("Comprobante de visita", "es-AR", WhatsAppTemplateCategory.Utility, "Comprobante {{1}}",
                [new WhatsAppTemplateVariable("Número", "VIS-000001")], WhatsAppTemplateHeaderFormat.Document);
            var status = WhatsAppTemplateState.CreateIssued("waba-" + sender, template.MetaName, template.MetaLanguage, template.Category, time);
            status.Apply("123456", WhatsAppTemplateStatus.Approved, template.Category, null, time);
            db.AddRange(template, status);
            return Task.FromResult(Result.Success(template.Id));
        }, CommitPolicy.OnSuccess, Ct);
        return result.Value;
    }

    private sealed class NoticeDocumentProbe(NoticeUploadProbe upload, ITenantContext tenant, Guid fileId) : IStructuredFormDocumentSource
    {
        public Task<bool> CanDispatchAsync(Guid id, CancellationToken ct) =>
            Task.FromResult(id == fileId && tenant.RequiredTenantId == upload.Organization);

        public Task<Result<StoredFileResponse>> OpenAsync(Guid id, CancellationToken ct)
        {
            Assert.Equal(fileId, id);
            upload.Organization = tenant.RequiredTenantId;
            return Task.FromResult(Result.Success(new StoredFileResponse(new MemoryStream("%PDF"u8.ToArray()),
                "application/pdf", "VIS-000001.pdf", StoredFileDelivery.Attachment)));
        }
    }

    private sealed class NoticeUploadProbe : IWhatsAppMediaClient
    {
        public Guid? Organization { get; set; }
        public int Calls { get; private set; }

        public async Task<WhatsAppMediaUploadResult> UploadAsync(string phoneNumberId, string token, Stream content, string mediaType,
            string fileName, CancellationToken ct)
        {
            await using var stream = content;
            Assert.Equal("application/pdf", mediaType);
            Assert.Equal("VIS-000001.pdf", fileName);
            Assert.Equal((int)'%', stream.ReadByte());
            Calls++;
            return new WhatsAppMediaUploadResult(WhatsAppMediaOutcome.Success, "444444");
        }

        public Task<WhatsAppMediaDownloadResult<T>> DownloadAsync<T>(string mediaId, string phoneNumberId, string token,
            Func<WhatsAppMediaDownload, CancellationToken, Task<T>> consume, CancellationToken ct) => throw new NotSupportedException();
    }
}

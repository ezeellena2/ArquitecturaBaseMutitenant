using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

public sealed partial class WhatsAppFormSendTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Assistant_offer_uses_the_live_recipient_and_seals_the_catalog_prefill_without_taking_the_chat(bool formsEnabled)
    {
        var cloud = new CapturingCloudHandler();
        await using var host = CreateHost(factory, new FakeGraph(), new PublishingFakeFlowClient(), new CapturedLogs(), cloud);
        using var owner = WhatsAppAttentionJourney.Client(host);
        using var visitor = WhatsAppAttentionJourney.Client(host);
        var (_, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        await FormsTestData.EnableAsync(factory, tenantId);
        await WhatsAppAssistantTurnTests.EnableAssistantAsync(host.Services, tenantId);
        var number = WhatsAppAttentionJourney.NewNumberId();
        using var connected = await WhatsAppAttentionJourney.ConnectAsync(owner, number, Ct);
        Assert.Equal(HttpStatusCode.Created, connected.StatusCode);
        var telephone = WhatsAppAttentionJourney.NewPhone();
        await ReceiveAndDrainAsync(host, visitor, number, telephone, "Necesito un service");
        var chatId = await FindChatIdAsync(owner, CustomersInbox, telephone);
        await MarkChatOutboxMessagesSentAsync(host.Services, tenantId, chatId);

        const string offeredLabel = "Repuesto reservado";
        var catalog = await FormsTestData.CreateManualAsync(factory, tenantId, "Repuestos", ("REF", offeredLabel));
        var customer = await CreateAndPublishFormAsync(owner, host.Services, "Pedido de service", "SVC", "Customers", catalog.Id);
        var employee = await CreateAndPublishFormAsync(owner, host.Services, "Parte interno", "PAR", "Employees", catalogId: null);
        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var db = services.GetRequiredService<ApplicationDbContext>();
        var unitOfWork = services.GetRequiredService<IUnitOfWork>();
        await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var definitions = await db.Set<FormDefinition>().Where(form => form.Id == customer.FormId || form.Id == employee.FormId)
                .ToArrayAsync(ct);
            foreach (var definition in definitions) Assert.True(definition.SetOfferWhen("Si pide un service").IsSuccess);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);

        var readChat = await db.Set<WhatsAppChat>().AsNoTracking().SingleAsync(chat => chat.Id == chatId, Ct);
        var recipient = StructuredRecipient.Contact(readChat.CustomerId!.Value);
        var forms = services.GetRequiredService<IStructuredFormSource>();
        var allOptions = await forms.ListOfferFormOptionsAsync(new ListFormsRequest(), Ct);
        Assert.Equal(new[] { employee.FormId, customer.FormId }, allOptions.Items.Select(option => option.Id));
        var searchedOptions = await forms.ListOfferFormOptionsAsync(new ListFormsRequest { Search = "service" }, Ct);
        var searchable = Assert.Single(searchedOptions.Items);
        Assert.Equal(new StructuredOfferFormOption(customer.FormId, "Pedido de service", StructuredFormAudience.Customers), searchable);
        var candidate = Assert.Single(await forms.ListOfferCandidatesAsync(recipient, Ct));
        Assert.Equal(customer.FormId, candidate.DefinitionId);
        Assert.Equal(customer.VersionId, candidate.VersionId);
        Assert.DoesNotContain(offeredLabel, JsonSerializer.Serialize(candidate), StringComparison.Ordinal);
        var field = candidate.Questions.Single(question => question.Type == StructuredQuestionType.Choice);
        var sendable = Assert.IsType<StructuredSendableForm>(await forms.FindSendableByVersionAsync(recipient, customer.VersionId, Ct));
        var option = Assert.Single(sendable.Offers[field.FieldId]);
        var issuer = services.GetRequiredService<IWhatsAppAssistantFormOfferIssuer>();
        var issued = await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var chat = await services.GetRequiredService<IWhatsAppChatRepository>().GetByIdForUpdateAsync(chatId, ct);
            Assert.NotNull(chat);
            chat.ChangeAttention(WhatsAppAttentionMode.Assistant, false, null, services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime);
            return await issuer.IssueAsync(chat, candidate.DefinitionId, candidate.VersionId,
                [new(field.FieldId, Choices: [new(option.ItemRef.ItemId, "No se confía en este nombre", catalog.Id)])], ct);
        }, CommitPolicy.OnSuccess, Ct);

        Assert.True(issued.IsSuccess, issued.IsFailure ? issued.Error.Code : null);
        var session = await db.Set<WhatsAppFlowSession>().AsNoTracking().SingleAsync(row => row.Id == issued.Value.SessionId, Ct);
        Assert.True(session.SentByAssistant);
        Assert.Null(session.SentByUserId);
        Assert.NotNull(session.ProtectedPrefill);
        Assert.DoesNotContain(offeredLabel, session.ProtectedPrefill, StringComparison.Ordinal);
        var protector = services.GetRequiredService<IPayloadProtector>();
        Assert.Contains(offeredLabel, protector.Unprotect(session.ProtectedPrefill, tenantId), StringComparison.Ordinal);
        Assert.ThrowsAny<CryptographicException>(() => protector.Unprotect(session.ProtectedPrefill, Guid.NewGuid()));
        Assert.Null((await db.Set<WhatsAppChat>().AsNoTracking().SingleAsync(row => row.Id == chatId, Ct)).AssigneeUserId);
        var entry = await db.Set<WhatsAppChatMessage>().AsNoTracking().SingleAsync(message => message.Id == issued.Value.MessageId, Ct);
        Assert.Equal(issued.Value.OutboxMessageId, entry.OutboxMessageId);
        Assert.Null(entry.AuthorUserId);
        Assert.Equal("Te preparé el formulario «Pedido de service» para que lo completes.", entry.Text);

        var retention = services.GetRequiredService<IWhatsAppChatRetentionRepository>();
        var cleared = await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            Assert.Equal(0, await retention.ClearExpiredPrefillsAsync(session.SentAtUtc.AddSeconds(-1), 1, ct));
            return Result.Success(await retention.ClearExpiredPrefillsAsync(session.SentAtUtc, 1, ct));
        }, CommitPolicy.OnSuccess, Ct);
        Assert.Equal(0, cleared.Value);
        Assert.Equal(session.ProtectedPrefill, (await db.Set<WhatsAppFlowSession>().AsNoTracking()
            .SingleAsync(row => row.Id == session.Id, Ct)).ProtectedPrefill);

        var action = WhatsAppAssistantAction.Decide(chatId, session.Id, 0, "OfferForm", null, customer.FormId, null, session.SentAtUtc);
        action.SealDelivery(entry.Id, issued.Value.OutboxMessageId);
        var registered = await unitOfWork.ExecuteInTransactionAsync(_ =>
        {
            services.GetRequiredService<IWhatsAppAssistantActionRepository>().Add(action);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(registered.IsSuccess);
        if (!formsEnabled) await FormPublicationExecutionTests.SetFormsEnabledAsync(host.Services, tenantId, enabled: false);
        await DrainOutboxAsync(host.Services);
        var delivery = await db.OutboxMessages.AsNoTracking().SingleAsync(row => row.Id == entry.OutboxMessageId, Ct);
        Assert.Equal(formsEnabled ? 1 : 0, cloud.OfferCount);
        Assert.Equal(formsEnabled ? OutboxStatus.Sent : OutboxStatus.Failed, delivery.Status);
        if (!formsEnabled) Assert.Equal(WhatsAppSendFailures.NotAllowed, delivery.LastErrorCode);
        var recorded = await db.Set<WhatsAppAssistantAction>().AsNoTracking().SingleAsync(row => row.Id == action.Id, Ct);
        Assert.Equal(formsEnabled, recorded.ProviderAttemptAtUtc.HasValue);
    }
}

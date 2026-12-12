using System.Net;
using System.Security.Claims;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

public sealed partial class WhatsAppFormSendTests
{
    [Fact]
    public async Task A_suggestion_created_before_taking_the_chat_or_republishing_cannot_send_but_a_fresh_suggestion_can()
    {
        await using var host = CreateHost(factory, new FakeGraph(), new PublishingFakeFlowClient());
        using var owner = WhatsAppAttentionJourney.Client(host);
        using var visitor = WhatsAppAttentionJourney.Client(host);
        var (actor, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        await FormsTestData.EnableAsync(factory, tenantId);
        var number = WhatsAppAttentionJourney.NewNumberId();
        using var connected = await WhatsAppAttentionJourney.ConnectAsync(owner, number, Ct);
        Assert.Equal(HttpStatusCode.Created, connected.StatusCode);
        var phone = WhatsAppAttentionJourney.NewPhone();
        await ReceiveAndDrainAsync(host, visitor, number, phone, "Necesito completar el formulario");
        var chatId = await FindChatIdAsync(owner, CustomersInbox, phone);
        await MarkChatOutboxMessagesSentAsync(host.Services, tenantId, chatId);
        const string formName = "Recibir el pedido";
        var form = await CreateAndPublishFormAsync(owner, host.Services, formName, "RPD", "Customers", catalogId: null);

        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var accessor = services.GetRequiredService<IHttpContextAccessor>();
        accessor.HttpContext = new DefaultHttpContext
        {
            RequestServices = services,
            User = new ClaimsPrincipal(new ClaimsIdentity([
                new Claim("sub", actor.UserId.ToString("D")), new Claim("access", "business"),
                new Claim("tenant_id", tenantId.ToString("D")),
            ], "test")),
        };
        try
        {
            using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId, TenantKind.Business);
            var now = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
            var unitOfWork = services.GetRequiredService<IUnitOfWork>();
            var actionRepository = services.GetRequiredService<IWhatsAppAssistantActionRepository>();
            var chatRepository = services.GetRequiredService<IWhatsAppChatRepository>();
            var db = services.GetRequiredService<ApplicationDbContext>();
            var version = await db.Set<FormVersion>().AsNoTracking().SingleAsync(row => row.Id == form.VersionId, Ct);
            var field = Assert.Single(FormDraft.QuestionsFromJson(version.QuestionsJson));
            const string proposed = "Revisar en el taller";
            var sealedPayload = new WhatsAppAssistantActionDetails(null, null, null)
            {
                FormSuggestion = new WhatsAppFormSuggestionPayload(form.VersionId, formName, StructuredSuggestionMode.Always,
                    [new StructuredCapturedValue(field.FieldId, Text: proposed)])
                {
                    VersionNumber = version.Number,
                    PrefillLabels = new Dictionary<Guid, string> { [field.FieldId] = field.Label },
                },
            }.Write();
            var beforeTaking = WhatsAppAssistantAction.SuggestForm(chatId, Guid.CreateVersion7(), 0, WhatsAppFormSuggestionKind.Operator,
                form.FormId, sealedPayload, now.AddMinutes(-2));
            var afterTaking = WhatsAppAssistantAction.SuggestForm(chatId, Guid.CreateVersion7(), 0, WhatsAppFormSuggestionKind.Operator,
                form.FormId, sealedPayload, now);
            var beforePublishing = WhatsAppAssistantAction.SuggestForm(chatId, Guid.CreateVersion7(), 0, WhatsAppFormSuggestionKind.Operator,
                form.FormId, sealedPayload, now);
            var dismissible = WhatsAppAssistantAction.SuggestForm(chatId, Guid.CreateVersion7(), 0, WhatsAppFormSuggestionKind.Operator,
                form.FormId, sealedPayload, now);
            var persisted = await unitOfWork.ExecuteInTransactionAsync(async token =>
            {
                var chat = await chatRepository.GetByIdForUpdateAsync(chatId, token);
                Assert.NotNull(chat);
                Assert.True(chat.Take(actor.UserId, now.AddMinutes(-1)).IsSuccess);
                actionRepository.Add(beforeTaking);
                actionRepository.Add(afterTaking);
                actionRepository.Add(beforePublishing);
                actionRepository.Add(dismissible);
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
            Assert.True(persisted.IsSuccess);

            var reader = services.GetRequiredService<IWhatsAppAssistantTurnReader>();
            var visible = await reader.ListFormSuggestionsAsync(WhatsAppInbox.Customers, chatId, WhatsAppFormSuggestionKind.Operator, now.AddHours(-1), Ct);
            Assert.DoesNotContain(visible, row => row.Id == beforeTaking.Id);
            var preview = Assert.Single(visible, row => row.Id == afterTaking.Id);
            Assert.Equal(version.Number, preview.VersionNumber);
            var previewField = Assert.Single(preview.Prefill!);
            Assert.Equal(field.FieldId, previewField.FieldId);
            Assert.Equal(field.Label, previewField.Label);
            Assert.Equal(proposed, previewField.Value.Text);

            var suggestions = services.GetRequiredService<IWhatsAppSuggestionService>();
            var oldChatDismissed = await suggestions.DismissAsync(WhatsAppInbox.Customers, chatId, beforeTaking.Id, Ct);
            Assert.Equal(WhatsAppErrors.SuggestionConversationChangedCode, oldChatDismissed.Error.Code);
            var staleChat = await suggestions.SendAsync(WhatsAppInbox.Customers, chatId, beforeTaking.Id, fieldIds: null, Ct);
            Assert.Equal(WhatsAppErrors.SuggestionConversationChangedCode, staleChat.Error.Code);
            Assert.True((await suggestions.DismissAsync(WhatsAppInbox.Customers, chatId, dismissible.Id, Ct)).IsSuccess);
            Assert.Equal(WhatsAppErrors.SuggestionAlreadyHandled.Code,
                (await suggestions.DismissAsync(WhatsAppInbox.Customers, chatId, dismissible.Id, Ct)).Error.Code);
            var outside = await suggestions.SendAsync(WhatsAppInbox.Customers, chatId, afterTaking.Id, [Guid.CreateVersion7()], Ct);
            Assert.Equal(WhatsAppErrors.SuggestionInvalidSelectionCode, outside.Error.Code);
            var sent = await suggestions.SendAsync(WhatsAppInbox.Customers, chatId, afterTaking.Id, [], Ct);
            Assert.True(sent.IsSuccess, sent.Error.Code);
            var session = await db.Set<WhatsAppFlowSession>().AsNoTracking().SingleAsync(row => row.Id == sent.Value.SessionId, Ct);
            Assert.Null(session.ProtectedPrefill);
            Assert.Equal(WhatsAppErrors.SuggestionAlreadyHandled.Code,
                (await suggestions.SendAsync(WhatsAppInbox.Customers, chatId, afterTaking.Id, fieldIds: null, Ct)).Error.Code);
            await MarkChatOutboxMessagesSentAsync(host.Services, tenantId, chatId);

            await FormsTestData.PublishWithRecordsAsync(factory, tenantId, form.FormId, actor.UserId, 0, now, (_, _) => []);
            var oldVersionDismissed = await suggestions.DismissAsync(WhatsAppInbox.Customers, chatId, beforePublishing.Id, Ct);
            Assert.Equal(WhatsAppErrors.SuggestionVersionChangedCode, oldVersionDismissed.Error.Code);
            var staleVersion = await suggestions.SendAsync(WhatsAppInbox.Customers, chatId, beforePublishing.Id, fieldIds: null, Ct);
            Assert.Equal(WhatsAppErrors.SuggestionVersionChangedCode, staleVersion.Error.Code);
            Assert.Equal(formName, staleVersion.Error.Metadata?[WhatsAppErrors.SuggestionFormNameKey]);
        }
        finally
        {
            accessor.HttpContext = null;
        }
    }
}

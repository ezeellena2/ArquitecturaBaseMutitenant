using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Files;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

public sealed partial class WhatsAppFormSendTests
{
    [Theory]
    [InlineData(1, false, false)]
    [InlineData(1, true, false)]
    [InlineData(2, false, false)]
    [InlineData(1, false, true)]
    public async Task A_document_proposal_sends_the_r14_prefill_once_and_seals_its_source(int count, bool manual, bool staleVersion)
    {
        var cloud = new CapturingCloudHandler();
        var origin = new OfferOrigin();
        await using var baseHost = CreateHost(factory, new FakeGraph(), new PublishingFakeFlowClient(), new CapturedLogs(), cloud);
        await using var host = baseHost.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IStructuredDocumentOriginGuard>().AddSingleton<IStructuredDocumentOriginGuard>(origin);
            if (staleVersion) services.AddSingleton<IConversationAgentReader>(new WhatsAppAssistantTurnTests.FakeAgent());
        }));
        using var owner = WhatsAppAttentionJourney.Client(host);
        using var visitor = WhatsAppAttentionJourney.Client(host);
        var (_, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        await FormsTestData.EnableAsync(factory, tenantId);
        await WhatsAppAssistantTurnTests.EnableAssistantAsync(host.Services, tenantId);
        var number = WhatsAppAttentionJourney.NewNumberId();
        using var connected = await WhatsAppAttentionJourney.ConnectAsync(owner, number, Ct);
        Assert.Equal(HttpStatusCode.Created, connected.StatusCode);
        var phone = WhatsAppAttentionJourney.NewPhone();
        await ReceiveAndDrainAsync(host, visitor, number, phone, "Acta de visita");
        var chatId = await FindChatIdAsync(owner, CustomersInbox, phone);
        await MarkChatOutboxMessagesSentAsync(host.Services, tenantId, chatId);
        var (formId, versionId, fieldId, attachmentId) = await PublishDocumentFormAsync(owner, host.Services);

        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId, TenantKind.Business);
        var db = services.GetRequiredService<ApplicationDbContext>();
        var now = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        const string explanation = "El encabezado coincide con el formulario.";
        const string rejectedExplanation = "Consultá https://example.invalid/ para continuar.";
        var stored = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async token =>
        {
            var chat = await db.Set<WhatsAppChat>().SingleAsync(row => row.Id == chatId, token);
            chat.ChangeAttention(manual ? WhatsAppAttentionMode.Person : WhatsAppAttentionMode.Assistant, false, null, now);
            var sha = new string('a', 64);
            var file = StoredFile.Create(new StoredFileData(FormDocument.FileUse, Guid.NewGuid().ToString("N"),
                null, "acta.pdf", "application/pdf", 16, sha, null, null), now);
            var messageId = Guid.NewGuid();
            var ids = new List<Guid>(count);
            db.Add(file);
            for (var index = 0; index < count; index++)
            {
                var document = FormDocument.Receive(file.Id, messageId, chatId, FormDocumentInbox.Customers,
                    null, chat.CustomerId, now, sourceRow: count == 1 ? null : index + 2);
                Assert.True(document.BeginRead("[]", now));
                var classification = JsonSerializer.Serialize(new
                {
                    offerExplanation = new { versionId, proposedAtUtc = now, chat.ChannelId, text = index == 0 ? explanation : rejectedExplanation },
                }, JsonSerializerOptions.Web);
                Assert.True(document.FinishClassified(sha, classification, [formId], null, now));
                var operation = document.ChooseReadCandidate(formId, versionId, now);
                Assert.NotNull(operation);
                var value = index == 0 ? "Sector A" : "Sector B";
                FormDocumentCheckedValue[] values = [new(fieldId, FormFixedValidationStatus.Valid, new(fieldId, Text: value))];
                Assert.True(document.FinishExtracted(operation.Value, JsonSerializer.Serialize(values, JsonSerializerOptions.Web), now));
                db.AddRange(document, StoredFileLink.Create(file.Id, FormDocument.FileUse, document.Id));
                ids.Add(document.Id);
            }
            origin.Current = new(chat.ChannelId, chatId, messageId, file.Id, null, StructuredRecipient.Contact(chat.CustomerId!.Value));
            return Result.Success(new AutoLoadFormDocument(tenantId, ids[0], chat.ChannelId, now, count == 1 ? null : ids,
                count == 1 ? null : count + 1));
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(stored.IsSuccess);

        var message = stored.Value;
        var expected = Assert.IsType<StructuredDocumentOrigin>(origin.Current);
        var reader = services.GetRequiredService<FormDocumentReadingPolicy>();
        Assert.True(reader.Owns(tenantId));
        Assert.True(await reader.CanReadAsync(Ct));
        Assert.True(await reader.CanInvokeProviderAsync(expected, Ct));
        Assert.NotNull(await reader.FindCandidateAsync(formId, expected.Sender, Ct));
        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync<Result>(async token =>
        {
            var source = services.GetRequiredService<IFormDocumentRepository>();
            var document = Assert.IsType<FormDocument>(await source.FindSnapshotAsync(message.DocumentId, token));
            Assert.NotNull(await reader.FindReclassificationOriginAsync(document, token));
            Assert.NotNull(await services.GetRequiredService<IStoredFileReader>().FindRetainedAsync(FormDocument.FileUse,
                new(document.FileId, document.Id), token));
            Assert.True(await services.GetRequiredService<IStructuredRecordActionChannel>().LockDocumentOfferAsync(expected, token));
            var offer = await services.GetRequiredService<IStructuredDocumentOfferSource>()
                .LockDocumentOfferAsync(new(message.DocumentId, message.ProposedAtUtc), message.ChannelId, chatId, token);
            Assert.NotNull(offer);
            if (staleVersion)
            {
                // El documento coincidió, pero al emitir ya no se puede ofrecer esa versión.
                var channel = services.GetRequiredService<IStructuredRecordActionChannel>();
                Assert.True((await channel.OfferDocumentAsync(offer with { VersionId = Guid.NewGuid() }, token)).IsSuccess);
            }
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);

        var consumer = services.GetRequiredService<IFormAutoLoadService>();
        var issued = await consumer.ConsumeAsync(stored.Value, Ct);
        Assert.True(issued.IsSuccess, issued.IsFailure ? issued.Error.Code : null);
        Assert.True((await consumer.ConsumeAsync(stored.Value, Ct)).IsSuccess);
        if (staleVersion)
        {
            var current = await db.Set<WhatsAppChat>().AsNoTracking().SingleAsync(row => row.Id == chatId, Ct);
            Assert.Equal(WhatsAppAttentionMode.Assistant, current.AttentionMode);
            Assert.Null(current.NeedsPersonAtUtc);
            var answer = await db.Set<WhatsAppAssistantAction>().AsNoTracking()
                .SingleAsync(row => row.ChatId == chatId && row.TurnId == expected.MessageId, Ct);
            Assert.NotNull(answer.OutboxMessageId);
            Assert.Contains("No pude enviarte el formulario", WhatsAppAssistantActionDetails.Read(answer.Details)?.Text);
            Assert.False(await db.Set<WhatsAppFlowSession>().AnyAsync(row => row.SourceRef == message.DocumentId, Ct));
            Assert.Equal(0, cloud.OfferCount);
            return;
        }
        if (manual)
        {
            Assert.False(await db.Set<WhatsAppFlowSession>().AnyAsync(row => row.SourceRef == stored.Value.DocumentId, Ct));
            var suggestion = await db.Set<WhatsAppAssistantAction>().AsNoTracking()
                .SingleAsync(row => row.ChatId == chatId && row.TurnId == stored.Value.DocumentId, Ct);
            Assert.Null(suggestion.ConsolidatedAtUtc);
            await AssertManualDocumentSuggestionAsync(owner, tenantId, chatId, suggestion.Id, fieldId);
            using var sent = await PostIdempotentAsync(owner, $"{CustomersInbox}/conversations/{chatId:D}/suggestions/{suggestion.Id:D}/send",
                new { fieldIds = new[] { fieldId } });
            Assert.Equal(HttpStatusCode.Accepted, sent.StatusCode);
        }

        var sourceIds = stored.Value.SpreadsheetDocumentIds?.ToArray() ?? [stored.Value.DocumentId];
        var sessions = await db.Set<WhatsAppFlowSession>().AsNoTracking()
            .Where(row => row.SourceRef != null && sourceIds.Contains(row.SourceRef.Value)).ToArrayAsync(Ct);
        Assert.Equal(count, sessions.Length);
        Assert.All(sessions, session =>
        {
            Assert.Equal(attachmentId, session.SourceAttachmentFieldId);
            Assert.Equal(!manual, session.SentByAssistant);
            Assert.NotNull(session.ProtectedPrefill);
        });
        var bindingId = sessions[0].BindingId;
        Assert.Equal(WhatsAppFlowLimits.DocumentProfile,
            await db.Set<WhatsAppFlowBinding>().Where(row => row.Id == bindingId).Select(row => row.Profile).SingleAsync(Ct));
        Assert.False(await db.Set<FormRecord>().AnyAsync(row => row.SourceDocumentId == stored.Value.DocumentId, Ct));
        await DrainOutboxAsync(host.Services);
        var wire = await cloud.WaitForFlowPayloadsAsync(count, Ct);
        Assert.Contains("Sector A", wire[0], StringComparison.Ordinal);
        Assert.Contains("acta.pdf", wire[0], StringComparison.Ordinal);
        if (manual)
            Assert.DoesNotContain(explanation, wire[0], StringComparison.Ordinal);
        else
            Assert.Contains(explanation, wire[0], StringComparison.Ordinal);
        if (count > 1)
        {
            Assert.Contains("1 de 2", wire[0], StringComparison.Ordinal);
            Assert.Contains("2 de 2", wire[1], StringComparison.Ordinal);
            Assert.Contains("Sector B", wire[1], StringComparison.Ordinal);
            Assert.DoesNotContain("example.invalid", wire[1], StringComparison.Ordinal);
        }
        if (count == 1 && !manual)
            await AssertDocumentReasonsAsync(owner, tenantId, chatId, expected, services);
    }

    private async Task AssertManualDocumentSuggestionAsync(HttpClient owner, Guid tenantId, Guid chatId, Guid suggestionId, Guid fieldId)
    {
        var route = $"{CustomersInbox}/conversations/{chatId:D}";
        var conversation = await owner.GetFromJsonAsync<JsonElement>(route, Ct);
        var visible = Assert.Single(conversation.GetProperty("suggestions").EnumerateArray());
        Assert.Equal(suggestionId, visible.GetProperty("id").GetGuid());
        var prefilled = Assert.Single(visible.GetProperty("prefill").EnumerateArray());
        Assert.Equal(fieldId, prefilled.GetProperty("fieldId").GetGuid());
        Assert.Equal("Sector A", prefilled.GetProperty("value").GetProperty("text").GetString());

        using var viewer = await FormsTestData.MemberAsync(factory, tenantId, Permissions.WhatsApp.Customers);
        var masked = await viewer.GetFromJsonAsync<JsonElement>(route, Ct);
        Assert.False(masked.TryGetProperty("suggestions", out _));
        using var deniedSend = await PostIdempotentAsync(viewer, $"{route}/suggestions/{suggestionId:D}/send", new { fieldIds = new[] { fieldId } });
        Assert.Equal(HttpStatusCode.NotFound, deniedSend.StatusCode);
        using var deniedDismiss = await viewer.PostAsync($"{route}/suggestions/{suggestionId:D}/dismiss", null, Ct);
        Assert.Equal(HttpStatusCode.NotFound, deniedDismiss.StatusCode);
    }

    private async Task AssertDocumentReasonsAsync(HttpClient owner, Guid tenantId, Guid chatId, StructuredDocumentOrigin origin,
        IServiceProvider services)
    {
        var written = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync<Result>(async token =>
        {
            var conversation = services.GetRequiredService<IStructuredDocumentConversation>();
            var reply = await conversation.LockReplyAsync(origin, token);
            Assert.NotNull(reply);
            await reply.SendAsync(new(Guid.NewGuid(), StructuredDocumentMessageKind.ChooseRecognition, ["Primera opción", "Segunda opción"]), token);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(written.IsSuccess);

        var route = $"{CustomersInbox}/conversations/{chatId:D}";
        var history = await owner.GetFromJsonAsync<JsonElement>(route, Ct);
        using var viewer = await FormsTestData.MemberAsync(factory, tenantId, Permissions.WhatsApp.Customers);
        var masked = await viewer.GetFromJsonAsync<JsonElement>(route, Ct);
        foreach (var expected in new[] { "Proposed", "Asked" })
        {
            var message = Assert.Single(history.GetProperty("messages").GetProperty("items").EnumerateArray(),
                row => row.TryGetProperty("documentAction", out var tag) && tag.GetString() == expected);
            var actionId = message.GetProperty("assistantActionId").GetGuid();
            var actionRoute = $"{route}/actions/{actionId:D}";
            var detail = await owner.GetFromJsonAsync<JsonElement>(actionRoute, Ct);
            var explanation = detail.GetProperty("documentReason");
            Assert.True(explanation.TryGetProperty(expected == "Proposed" ? "verified" : "uncertain", out _));
            Assert.DoesNotContain("Sector A", detail.GetRawText(), StringComparison.Ordinal);
            Assert.DoesNotContain("acta.pdf", detail.GetRawText(), StringComparison.Ordinal);
            Assert.DoesNotContain("Primera opción", detail.GetRawText(), StringComparison.Ordinal);

            var hidden = Assert.Single(masked.GetProperty("messages").GetProperty("items").EnumerateArray(),
                row => row.GetProperty("id").GetGuid() == message.GetProperty("id").GetGuid());
            Assert.False(hidden.TryGetProperty("documentAction", out _));
            Assert.False(hidden.TryGetProperty("assistantActionId", out _));
            using var denied = await viewer.GetAsync(actionRoute, Ct);
            Assert.Equal(HttpStatusCode.NotFound, denied.StatusCode);
        }
    }

    private static async Task<(Guid FormId, Guid VersionId, Guid FieldId, Guid AttachmentId)> PublishDocumentFormAsync(
        HttpClient client, IServiceProvider services)
    {
        using var created = await PostIdempotentAsync(client, FormsRoot, new
        {
            name = "Acta de visita",
            prefix = "ACT",
            audience = "Customers",
            submitLabel = "Registrar",
            questions = new object[]
            {
                new { type = "ShortText", label = "Resumen", required = true, maxLength = 80 },
                new { type = "Document", label = "Original", required = true, minFiles = 1, maxFiles = 1 },
            },
        });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var draft = await ReadJsonAsync(created);
        var formId = draft.GetProperty("id").GetGuid();
        var fieldId = draft.GetProperty("questions")[0].GetProperty("fieldId").GetGuid();
        var attachmentId = draft.GetProperty("questions")[1].GetProperty("fieldId").GetGuid();
        using var updated = await client.PutAsJsonAsync($"{FormsRoot}/{formId}/draft", new
        {
            name = "Acta de visita",
            prefix = "ACT",
            audience = "Customers",
            submitLabel = "Registrar",
            version = draft.GetProperty("version").GetUInt32(),
            questions = new object[]
            {
                new { fieldId, type = "ShortText", label = "Resumen", required = true, maxLength = 80 },
                new { fieldId = attachmentId, type = "Document", label = "Original", required = true, minFiles = 1, maxFiles = 1 },
            },
            reading = new
            {
                recognition = "Acta de visita con sector",
                writtenByAi = false,
                fields = new[] { new { fieldId, data = "Sector", validations = Array.Empty<string>() } },
                duplicateFieldIds = Array.Empty<Guid>(),
                attachmentFieldId = attachmentId,
            },
        }, Ct);
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);

        var check = await CheckAsync(client, formId);
        Assert.True(check.GetProperty("canPublish").GetBoolean());
        using var publication = await PostIdempotentAsync(client, $"{FormsRoot}/{formId}/publications",
            new { contentHash = check.GetProperty("contentHash").GetString() });
        Assert.Equal(HttpStatusCode.Accepted, publication.StatusCode);
        await FormPublicationsTests.RunPublicationAsync(services, publication);
        var detail = await client.GetFromJsonAsync<JsonElement>($"{FormsRoot}/{formId}", Ct);
        return (formId, detail.GetProperty("activeVersion").GetProperty("id").GetGuid(), fieldId, attachmentId);
    }

    private sealed class OfferOrigin : IStructuredDocumentOriginGuard
    {
        public StructuredDocumentOrigin? Current { get; set; }

        public Task<bool> IsCurrentAsync(StructuredDocumentOrigin origin, CancellationToken ct) => Task.FromResult(origin == Current);

        public Task<Guid?> FindCaptureChannelAsync(Guid conversationId, Guid? companyId, StructuredRecipient sender, CancellationToken ct) =>
            Task.FromResult<Guid?>(Current is { } origin && origin.ConversationId == conversationId
                && origin.CompanyId == companyId && origin.Sender == sender ? origin.ChannelId : null);
    }
}

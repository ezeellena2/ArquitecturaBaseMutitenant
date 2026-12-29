using System.Net;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Common.Conversations;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Files;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>Reentrega del adjunto sin destino, con el chat y la salida durable en PostgreSQL y sin proveedores externos.</summary>
[Collection(ManualJobsGroup.Name)]
public sealed class WhatsAppDocumentMenuTests(ManualJobsFixture fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("photo")]
    [InlineData("pdf")]
    [InlineData("disabled")]
    [InlineData("removed")]
    [InlineData("no-options")]
    [InlineData("ask-person")]
    [InlineData("context")]
    [InlineData("quote")]
    [InlineData("quoted-context")]
    [InlineData("file")]
    [InlineData("polite")]
    [InlineData("negative")]
    [InlineData("configured")]
    [InlineData("reader")]
    [InlineData("manual")]
    [InlineData("expired")]
    [InlineData("take-before-post")]
    [InlineData("option-removed")]
    [InlineData("team-changed")]
    [InlineData("reconnect")]
    [InlineData("quota")]
    [InlineData("form-changed")]
    [InlineData("module-revoked")]
    [InlineData("not-found")]
    [InlineData("expire-outbox")]
    public async Task Each_unmatched_attachment_has_at_most_one_current_reply(string scenario)
    {
        var agent = new WhatsAppAssistantTurnTests.FakeAgent();
        await using var graph = WhatsAppAttentionJourney.Host(fixture.Factory, new FakeGraph { HasPayment = scenario != "quota" });
        await using var cloud = graph.WithFakeCloud();
        await using var host = cloud.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<IConversationAgent>(agent);
            services.AddSingleton<IConversationAgentReader>(scenario == "configured" ? new WithHandoff(agent) : agent);
            if (scenario != "reader") services.AddSingleton<Predicate<PrepareWhatsAppFormDocument>>(static _ => true);
            if (scenario is "removed" or "not-found")
                services.AddSingleton<IStructuredDocumentSink>(new MissingSink(scenario == "removed"));
        }));
        using var owner = WhatsAppAttentionJourney.Client(host);
        var (account, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(fixture.Factory, host, owner, Ct);
        await WhatsAppAssistantTurnTests.EnableAssistantAsync(host.Services, tenantId);
        if (scenario is not ("disabled" or "removed")) await FormsTestData.EnableAsync(host, tenantId);
        var number = WhatsAppAttentionJourney.NewNumberId();
        using var connected = await WhatsAppAttentionJourney.ConnectAsync(owner, number, Ct);
        Assert.Equal(HttpStatusCode.Created, connected.StatusCode);
        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId, TenantKind.Business);
        var db = services.GetRequiredService<ApplicationDbContext>();
        var channel = await db.Set<WhatsAppChannel>().AsNoTracking().SingleAsync(row => row.PhoneNumberId == number, Ct);
        var job = await StageAsync(services, db, tenantId, channel.Id, scenario);
        var input = new WhatsAppInboundChannel(channel.Id, tenantId, number, channel.Status, true, channel.UsageTimeZoneId);
        if (scenario == "form-changed")
        {
            await CheckChangedFormAsync(host.Services, services, db, input, job, account.UserId);
            return;
        }
        await ConsumeAsync(host.Services, job with { TenantId = Guid.NewGuid() }, false);
        Assert.False(await db.Set<WhatsAppAssistantAction>().AnyAsync(row => row.ChatId == job.ChatId, Ct));
        await ConsumeAsync(host.Services, job, scenario == "not-found");
        await ConsumeAsync(host.Services, job, scenario == "not-found");

        var chat = await db.Set<WhatsAppChat>().AsNoTracking().SingleAsync(row => row.Id == job.ChatId, Ct);
        var actions = await db.Set<WhatsAppAssistantAction>().AsNoTracking().Where(row => row.ChatId == job.ChatId).ToArrayAsync(Ct);
        Assert.Equal(0, agent.Proposals);
        Assert.False(await services.GetRequiredService<IStructuredDocumentSink>().HasReceiptAsync(job.MessageId, Ct));
        Assert.Null(chat.AssistantTeamMenuOutboxId);
        Assert.Null(chat.TeamId);
        Assert.Null(chat.AssistantBurstMessageId);
        if (scenario is "manual" or "expired" or "not-found" or "reader")
        {
            Assert.Empty(actions);
            Assert.Null(chat.NeedsPersonAtUtc);
            return;
        }

        var action = Assert.Single(actions);
        Assert.Equal(job.MessageId, action.TurnId);
        if (scenario is "ask-person" or "context" or "polite" or "configured")
        {
            Assert.Equal(WhatsAppNeedsPersonReason.RequestedPerson, chat.NeedsPersonReason);
            Assert.Equal(WhatsAppAttentionMode.Person, chat.AttentionMode);
            Assert.Equal(nameof(ConversationActionKind.Handoff), action.Kind);
            if (action.OutboxMessageId is { } handoffId)
                Assert.Null((await ReadMessageAsync(services, db, handoffId)).ListRows);
            return;
        }

        Assert.Equal(WhatsAppAttentionMode.Assistant, chat.AttentionMode);
        Assert.Null(chat.NeedsPersonAtUtc);
        Assert.NotNull(action.QuotaPurpose);
        var id = Assert.IsType<Guid>(action.OutboxMessageId);
        var outbound = await ReadMessageAsync(services, db, id);
        Assert.True(outbound.AssistantManaged);
        Assert.Contains("formulario", outbound.Body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("cargado", outbound.Body, StringComparison.OrdinalIgnoreCase);
        if (scenario == "no-options")
        {
            Assert.Null(outbound.ListButton);
            Assert.Null(outbound.ListRows);
            Assert.Contains("persona", outbound.Body, StringComparison.OrdinalIgnoreCase);
        }
        else
        {
            Assert.Equal("Ver opciones", outbound.ListButton);
            Assert.Equal("Horarios", Assert.Single(outbound.ListRows!).Title);
        }
        if (scenario == "take-before-post")
            await ChangeAsync(services, job.ChatId, null);
        if (scenario == "module-revoked") await WhatsAppAttentionJourney.DisableAsync(host, tenantId, Ct);
        if (scenario == "expire-outbox")
        {
            var now = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
            Assert.True((await services.GetRequiredService<IOutboxDispatchService>().RecordExpiredAsync("whatsapp", id, now, Ct)).IsSuccess);
            Assert.Null((await db.Set<WhatsAppChat>().AsNoTracking().SingleAsync(row => row.Id == chat.Id, Ct)).NeedsPersonAtUtc);
            return;
        }

        await using var delivery = host.Services.CreateAsyncScope();
        using var sending = delivery.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId, TenantKind.Business);
        var ready = await delivery.ServiceProvider.GetRequiredService<IWhatsAppAssistantDeliveryService>().BeginAsync(id, outbound, channel.Id, Ct);
        Assert.True(ready.IsSuccess);
        Assert.Equal(scenario is not ("take-before-post" or "module-revoked"), ready.Value);
        if (scenario is not ("photo" or "option-removed" or "team-changed" or "reconnect" or "quota")) return;
        await ConsumeAsync(host.Services, job, false);
        Assert.Equal(1, await db.Set<WhatsAppAssistantAction>().CountAsync(row => row.ChatId == chat.Id, Ct));
        var retired = scenario is "option-removed" or "team-changed";
        if (retired) await ChangeAsync(services, chat.Id, channel.Id, scenario == "team-changed");
        // Vuelta a la versión lectora. Otra copia procesa la lista pendiente sin poder empezar a ofrecer listas.
        await using var rollback = cloud.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<IConversationAgent>(agent);
            services.AddSingleton<IConversationAgentReader>(agent);
            services.AddSingleton<Predicate<PrepareWhatsAppFormDocument>>(static _ => false);
        }));
        var payload = outbound.ListRows![0].Id;
        var decisions = db.Set<WhatsAppAssistantAction>().AsNoTracking().Where(row => row.ChatId == chat.Id);
        var replies = db.Set<WhatsAppChatMessage>().AsNoTracking()
            .Where(row => row.ChatId == chat.Id && row.Direction == WhatsAppMessageDirection.Outbound && row.Id != action.MessageId);
        if (scenario is "reconnect" or "quota")
        {
            if (scenario == "quota") await WhatsAppAttentionJourney.SpendFreeServiceQuotaAsync(host.Services, channel.Id, Ct);
            else await SetConnectivityAsync(services, channel.Id, false);
            await ChooseAsync(rollback.Services, tenantId, input, chat.Id, payload);
            Assert.Null((await decisions.SingleAsync(Ct)).SelectedButtonPosition);
            Assert.False(await replies.AnyAsync(Ct));
            await SetConnectivityAsync(services, channel.Id, true);
        }

        await Task.WhenAll(ChooseAsync(rollback.Services, tenantId, input, chat.Id, payload),
            ChooseAsync(host.Services, tenantId, input, chat.Id, payload));
        var final = await db.Set<WhatsAppChat>().AsNoTracking().SingleAsync(row => row.Id == chat.Id, Ct);
        Assert.Null(final.TeamId);
        Assert.Null(final.NeedsPersonAtUtc);
        Assert.Equal(WhatsAppAttentionMode.Assistant, final.AttentionMode);
        if (retired)
        {
            Assert.Null((await decisions.SingleAsync(Ct)).SelectedButtonPosition);
            Assert.False(await replies.AnyAsync(Ct));
            return;
        }

        Assert.Equal(0, (await decisions.SingleAsync(row => row.Id == action.Id, Ct)).SelectedButtonPosition);
        var answer = await decisions.SingleAsync(row => row.Id != action.Id, Ct);
        Assert.Equal(action.Id, answer.TurnId);
        Assert.Equal(answer.MessageId, (await replies.SingleAsync(Ct)).Id);
        var replyId = Assert.IsType<Guid>(answer.OutboxMessageId);
        await using var reader = rollback.Services.CreateAsyncScope();
        using var context = reader.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId, TenantKind.Business);
        var reply = await ReadMessageAsync(reader.ServiceProvider, db, replyId);
        Assert.Equal("De 9 a 18", reply.Body);
        Assert.Null(reply.ListRows);
        var attempt = await reader.ServiceProvider.GetRequiredService<IWhatsAppAssistantDeliveryService>().BeginAsync(replyId, reply, channel.Id, Ct);
        Assert.True(attempt.IsSuccess && attempt.Value);
        Assert.NotNull((await decisions.SingleAsync(row => row.Id == answer.Id, Ct)).ProviderAttemptAtUtc);
    }

    private static async Task<WhatsAppOutboundMessage> ReadMessageAsync(IServiceProvider services, ApplicationDbContext db, Guid id)
    {
        var encrypted = await db.Set<OutboxMessage>().AsNoTracking().Where(row => row.Id == id).Select(row => row.EncryptedPayload).SingleAsync(Ct);
        var outbound = Assert.IsType<WhatsAppOutboundMessage>(JsonSerializer.Deserialize<WhatsAppOutboundMessage>(
            services.GetRequiredService<IPayloadProtector>().Unprotect(encrypted)));
        outbound.Validate();
        return outbound;
    }

    private static async Task SetConnectivityAsync(IServiceProvider services, Guid channelId, bool restore)
    {
        Assert.True((await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            var number = await services.GetRequiredService<IWhatsAppChannelRepository>().GetAsync(channelId, ct);
            var now = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
            Assert.True(restore ? number!.ApplyCheck(true, WhatsAppQualityRating.Unknown, now) : number!.MarkReconnectRequired());
            services.GetRequiredService<ISecurityEventRepository>().Add(SecurityEvent.ForTenantFeatures(
                AuditActorKind.System, Guid.Empty, number!.OrganizationId!.Value, "WhatsApp document menu connectivity fixture", now));
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct)).IsSuccess);
    }

    private static async Task ConsumeAsync(IServiceProvider root, PrepareWhatsAppFormDocument job, bool failure)
    {
        await using var scope = root.CreateAsyncScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(job.TenantId!.Value, TenantKind.Business);
        var result = await scope.ServiceProvider.GetRequiredService<IWhatsAppFormDocumentService>().ConsumeAsync(job, Ct);
        Assert.Equal(failure, result.IsFailure);
    }

    private static async Task<PrepareWhatsAppFormDocument> StageAsync(IServiceProvider services, ApplicationDbContext db,
        Guid tenantId, Guid channelId, string scenario)
    {
        var at = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime.AddHours(scenario == "expired" ? -25 : 0);
        var phone = PhoneNumber.Create(WhatsAppAttentionJourney.NewPhone()).Value;
        var customer = WhatsAppCustomer.Create(phone, at.AddMinutes(-1));
        var chat = WhatsAppChat.ForCustomer(channelId, phone, customer.Id, at.AddMinutes(-1));
        if (scenario != "manual") chat.SetInitialAttention(WhatsAppAttentionMode.Assistant);
        chat.RecordInbound(at.AddMinutes(-1), "Hola");
        var caption = scenario switch
        {
            "pdf" => null,
            "ask-person" => "Quiero hablar con una persona.",
            "context" => "Adjunto la factura. Quiero hablar con una persona.",
            "quote" => "La factura dice: «Quiero hablar con una persona.»",
            "quoted-context" => "Reenvío «Adjunto la factura. Quiero hablar con una persona. Gracias».",
            "polite" => "Por favor, quiero hablar con una persona.",
            "negative" => "Adjunto la factura. No quiero hablar con una persona.",
            _ => "¿Dónde va esto?",
        };
        var pdf = scenario == "pdf";
        var mediaType = pdf ? "application/pdf" : "image/jpeg";
        var message = WhatsAppChatMessage.Inbound(chat.Id, "wamid." + Guid.NewGuid().ToString("N"), caption,
            pdf ? WhatsAppMediaKind.Document : WhatsAppMediaKind.Image, at);
        var file = StoredFile.Create(new StoredFileData(WhatsAppChatMediaPolicy.Use, Guid.NewGuid().ToString("N"), null,
            pdf ? "doc.pdf" : scenario == "file" ? "Quiero hablar con una persona.jpg" : "doc.jpg", mediaType, 16, new string('a', 64), null, null), at);
        var link = WhatsAppChatFile.Inbound(message, "123", mediaType, null, null);
        link.Store(file.Id);
        chat.RecordInbound(at, caption);
        var bot = WhatsAppBot.Create(channelId);
        WhatsAppBotOption[] menu = scenario == "no-options" ? [] : [new(Guid.NewGuid(), "Horarios", WhatsAppBotAction.Reply, null, "De 9 a 18")];
        var team = scenario == "team-changed" ? WhatsAppTeam.Create("Ventas", WhatsAppInbox.Customers, null, []) : null;
        if (team is not null) menu = [new(Guid.NewGuid(), "Horarios", WhatsAppBotAction.Team, team.Id, null)];
        Assert.True(bot.Update("Hola", "Cerrado", WhatsAppChannel.PlatformUsageTimeZoneId, [], menu, false, false, null).IsSuccess);
        Assert.True((await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            db.AddRange(customer, chat, file, message, link, bot);
            if (team is not null) db.Add(team);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct)).IsSuccess);
        return new(tenantId, chat.Id, message.Id);
    }

    private static async Task ChangeAsync(IServiceProvider services, Guid chatId, Guid? channelId, bool changeTeam = false)
    {
        Assert.True((await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            if (channelId is { } id)
            {
                var bot = await services.GetRequiredService<IWhatsAppBotRepository>().GetAsync(id, null, ct);
                WhatsAppBotOption[] updated = [];
                if (changeTeam)
                {
                    var team = WhatsAppTeam.Create("Administración", WhatsAppInbox.Customers, null, []);
                    services.GetRequiredService<ApplicationDbContext>().Add(team);
                    updated = [Assert.Single(bot!.Options) with { TeamId = team.Id }];
                }
                Assert.True(bot!.Update("Hola", "Cerrado", bot.TimeZoneId, [], updated, false, false, null).IsSuccess);
            }
            else
            {
                var chat = await services.GetRequiredService<IWhatsAppChatRepository>().GetByIdForUpdateAsync(chatId, ct);
                chat!.ChangeAttention(WhatsAppAttentionMode.Person, false, null, services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime);
            }
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct)).IsSuccess);
    }

    private static async Task CheckChangedFormAsync(IServiceProvider root, IServiceProvider services, ApplicationDbContext db,
        WhatsAppInboundChannel channel, PrepareWhatsAppFormDocument job, Guid ownerId)
    {
        var now = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var chat = await db.Set<WhatsAppChat>().AsNoTracking().SingleAsync(row => row.Id == job.ChatId, Ct);
        var file = await db.Set<WhatsAppChatFile>().AsNoTracking().SingleAsync(row => row.MessageId == job.MessageId, Ct);
        var sender = StructuredRecipient.Contact(chat.CustomerId!.Value);
        var draft = FormDefinition.Create("Factura", "FAC", FormAudience.Customers, "Enviar",
            [new(null, FormQuestionType.ShortText, "Detalle", null, true, 80, null, null, null, null, null, [])], []).Value.ReadDraft();
        var field = draft.Questions[0].FieldId;
        var reading = new FormReading("Factura", false, [new(field, "Detalle de la factura", [], null)], [field], null);
        var definition = FormDefinition.CreateCopy("Factura", "FAC", draft with { Reading = reading }).Value;
        var state = FormDefinitionState.Create(definition.Id);
        var first = FormVersion.Seal(definition, 1, ownerId, now.AddMinutes(-1)).Value;
        state.Activate(first.Id);
        var document = FormDocument.Receive(file.FileId!.Value, job.MessageId, job.ChatId, FormDocumentInbox.Customers, null, chat.CustomerId, now);
        // La lectura ambigua detectó dos candidatos, uno solo disponible en el canal.
        var read = new StructuredDocumentClassification([definition.Id, Guid.NewGuid()], "Factura", null)
        {
            ChoiceVersions = new Dictionary<Guid, Guid> { [definition.Id] = first.Id },
        };
        Assert.True(document.BeginRead("[]", now));
        Assert.True(document.FinishClassified(new string('a', 64), JsonSerializer.Serialize(read, JsonSerializerOptions.Web),
            read.DefinitionIds, null, now, offeredChoices: [definition.Id]));
        var work = services.GetRequiredService<IUnitOfWork>();
        Assert.True((await work.ExecuteInTransactionAsync(_ =>
        {
            db.AddRange(definition, state, first, document);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct)).IsSuccess);
        var policy = services.GetRequiredService<FormDocumentReadingPolicy>();
        Assert.True(document.CanResolveReadingChoice(now, await policy.EffectiveLimitsAsync(Ct)));
        Assert.True(await policy.CanReadOriginAsync(new(channel.Id, chat.Id, job.MessageId, document.FileId, null, sender), Ct));
        Assert.Equal(first.Id, (await policy.FindCandidateAsync(definition.Id, sender, Ct))?.Model.VersionId);
        var payload = WhatsAppDocumentChoicePayload.Create(document.Id, 1);
        var next = FormVersion.Seal(definition, 2, ownerId, now).Value;
        Assert.True((await work.ExecuteInTransactionAsync(_ =>
        {
            db.Add(next);
            db.Attach(state);
            state.Activate(next.Id);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct)).IsSuccess);
        Assert.Equal(next.Id, (await policy.FindCandidateAsync(definition.Id, sender, Ct))?.Model.VersionId);
        await ChooseAsync(root, job.TenantId!.Value, channel, job.ChatId, payload);
        var unchanged = await db.Set<FormDocument>().AsNoTracking().SingleAsync(row => row.Id == document.Id, Ct);
        Assert.Null(unchanged.ExtractionOperationId);
        Assert.Equal(FormDocumentState.Unclassified, unchanged.State);
        Assert.False(await db.Set<WhatsAppAssistantAction>().AnyAsync(row => row.ChatId == job.ChatId, Ct));
        Assert.False(await db.Set<WhatsAppChatMessage>().AnyAsync(row => row.ChatId == job.ChatId && row.Direction == WhatsAppMessageDirection.Outbound, Ct));
    }

    private static async Task ChooseAsync(IServiceProvider root, Guid tenantId, WhatsAppInboundChannel channel, Guid chatId, string payload)
    {
        await using var scope = root.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId, TenantKind.Business);
        Assert.True((await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            var chat = await services.GetRequiredService<IWhatsAppChatRepository>().GetByIdForUpdateAsync(chatId, ct);
            var now = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
            Assert.True(await services.GetRequiredService<WhatsAppDocumentChoiceWriter>().TryApplyAsync(chat!, channel, payload, true, now, ct));
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct)).IsSuccess);
    }

    private sealed class WithHandoff(WhatsAppAssistantTurnTests.FakeAgent agent) : IConversationAgentReader
    {
        public async Task<Result<ConversationAgentConfig>> GetAsync(Guid? agentId, CancellationToken ct)
        {
            var config = (await agent.GetAsync(agentId, ct)).Value;
            var pass = new ConversationAgentCase(ConversationCasePolicy.FallbackCaseId, "", "", ConversationCaseAudience.Both,
                ConversationInputKind.Any, new(ConversationActionKind.Handoff, null, null, null), 1, true)
            { IsFallback = true };
            return config with { Cases = [.. config.Cases, pass] };
        }

        public Task<Result<PagedResult<ConversationAgentIdentity>>> ListAsync(ConversationAgentListRequest request, CancellationToken ct) =>
            agent.ListAsync(request, ct);
        public Task<Result<ConversationAgentFilterCounts>> CountAsync(string? search, CancellationToken ct) => agent.CountAsync(search, ct);
        public Task<bool> HasMultipleActiveAsync(CancellationToken ct) => agent.HasMultipleActiveAsync(ct);
        public Task<bool> LockActiveAsync(Guid agentId, CancellationToken ct) => agent.LockActiveAsync(agentId, ct);
        public Task<IReadOnlyList<ConversationAgentIdentity>> ReadIdentitiesAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct) =>
            agent.ReadIdentitiesAsync(ids, ct);
    }

    private sealed class MissingSink(bool removed) : IStructuredDocumentSink
    {
        public Task<bool> HasReceiptAsync(Guid sourceMessageId, CancellationToken ct) => Task.FromResult(false);
        public Task<Result<StructuredDocumentReceipt>> ReceiveAsync(StructuredIncomingDocument document, CancellationToken ct) =>
            Task.FromResult(Result.Failure<StructuredDocumentReceipt>(removed ? ContractErrors.NotImplemented : Error.NotFound("Form.Document.Missing", "Missing")));
    }
}

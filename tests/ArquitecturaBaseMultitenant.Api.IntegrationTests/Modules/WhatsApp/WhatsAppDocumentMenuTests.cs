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
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using ArquitecturaBaseMultitenant.Domain.Files;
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
    [InlineData("polite")]
    [InlineData("negative")]
    [InlineData("configured")]
    [InlineData("reader")]
    [InlineData("manual")]
    [InlineData("expired")]
    [InlineData("take-before-post")]
    [InlineData("option-removed")]
    [InlineData("module-revoked")]
    [InlineData("not-found")]
    [InlineData("expire-outbox")]
    public async Task Each_unmatched_attachment_has_at_most_one_current_reply(string scenario)
    {
        var agent = new WhatsAppAssistantTurnTests.FakeAgent();
        await using var graph = WhatsAppAttentionJourney.Host(fixture.Factory, new FakeGraph());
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
        var (_, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(fixture.Factory, host, owner, Ct);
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
        if (scenario is "ask-person" or "polite" or "configured")
        {
            Assert.Equal(WhatsAppNeedsPersonReason.RequestedPerson, chat.NeedsPersonReason);
            Assert.Equal(WhatsAppAttentionMode.Person, chat.AttentionMode);
            return;
        }

        Assert.Equal(WhatsAppAttentionMode.Assistant, chat.AttentionMode);
        Assert.Null(chat.NeedsPersonAtUtc);
        Assert.NotNull(action.QuotaPurpose);
        var id = Assert.IsType<Guid>(action.OutboxMessageId);
        var encrypted = await db.Set<OutboxMessage>().AsNoTracking().Where(row => row.Id == id).Select(row => row.EncryptedPayload).SingleAsync(Ct);
        var outbound = Assert.IsType<WhatsAppOutboundMessage>(JsonSerializer.Deserialize<WhatsAppOutboundMessage>(
            services.GetRequiredService<IPayloadProtector>().Unprotect(encrypted)));
        outbound.Validate();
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
        if (scenario is not ("photo" or "option-removed")) return;
        await ConsumeAsync(host.Services, job, false);
        Assert.Equal(1, await db.Set<WhatsAppAssistantAction>().CountAsync(row => row.ChatId == chat.Id, Ct));
        if (scenario == "option-removed") await ChangeAsync(services, chat.Id, channel.Id);
        var input = new WhatsAppInboundChannel(channel.Id, tenantId, number, channel.Status, true, channel.UsageTimeZoneId);
        // Vuelta a la versión lectora. Otra copia procesa la lista pendiente sin poder empezar a ofrecer listas.
        await using var rollback = cloud.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<IConversationAgent>(agent);
            services.AddSingleton<IConversationAgentReader>(agent);
            services.AddSingleton<Predicate<PrepareWhatsAppFormDocument>>(static _ => false);
        }));
        await ChooseAsync(rollback.Services, tenantId, input, chat.Id, outbound.ListRows![0].Id);
        await ChooseAsync(rollback.Services, tenantId, input, chat.Id, outbound.ListRows![0].Id);
        Assert.Equal(scenario == "photo" ? 1 : 0, await db.Set<WhatsAppChatMessage>()
            .CountAsync(row => row.ChatId == chat.Id && row.Direction == WhatsAppMessageDirection.Outbound && row.Id != action.MessageId, Ct));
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
            "polite" => "Por favor, quiero hablar con una persona.",
            "negative" => "No quiero hablar con una persona.",
            _ => "¿Dónde va esto?",
        };
        var pdf = scenario == "pdf";
        var mediaType = pdf ? "application/pdf" : "image/jpeg";
        var message = WhatsAppChatMessage.Inbound(chat.Id, "wamid." + Guid.NewGuid().ToString("N"), caption,
            pdf ? WhatsAppMediaKind.Document : WhatsAppMediaKind.Image, at);
        var file = StoredFile.Create(new StoredFileData(WhatsAppChatMediaPolicy.Use, Guid.NewGuid().ToString("N"), null,
            pdf ? "doc.pdf" : "doc.jpg", mediaType, 16, new string('a', 64), null, null), at);
        var link = WhatsAppChatFile.Inbound(message, "123", mediaType, null, null);
        link.Store(file.Id);
        chat.RecordInbound(at, caption);
        var bot = WhatsAppBot.Create(channelId);
        WhatsAppBotOption[] menu = scenario == "no-options" ? [] : [new(Guid.NewGuid(), "Horarios", WhatsAppBotAction.Reply, null, "De 9 a 18")];
        Assert.True(bot.Update("Hola", "Cerrado", WhatsAppChannel.PlatformUsageTimeZoneId, [], menu, false, false, null).IsSuccess);
        Assert.True((await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            db.AddRange(customer, chat, file, message, link, bot);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct)).IsSuccess);
        return new(tenantId, chat.Id, message.Id);
    }

    private static async Task ChangeAsync(IServiceProvider services, Guid chatId, Guid? channelId)
    {
        Assert.True((await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            if (channelId is { } id)
            {
                var bot = await services.GetRequiredService<IWhatsAppBotRepository>().GetAsync(id, null, ct);
                Assert.True(bot!.Update("Hola", "Cerrado", bot.TimeZoneId, [], [], false, false, null).IsSuccess);
            }
            else
            {
                var chat = await services.GetRequiredService<IWhatsAppChatRepository>().GetByIdForUpdateAsync(chatId, ct);
                chat!.ChangeAttention(WhatsAppAttentionMode.Person, false, null, services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime);
            }
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct)).IsSuccess);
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

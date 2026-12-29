using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Models.Features;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Files;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

[Collection(ApiTestGroup.Name)]
public sealed class WhatsAppChatAudioTests(ApiFactory factory)
{
    private const string Text = "Necesito ayuda con mi pedido.";
    private static byte[] Audio => "audio de prueba"u8.ToArray();
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task Stored_audio_is_transcribed_once_or_asks_for_text_without_handoff(bool unavailable, bool exhausted)
    {
        var speech = new Speech(unavailable);
        var agent = new WhatsAppAssistantTurnTests.FakeAgent();
        await using var graph = WhatsAppAttentionJourney.Host(factory, new FakeGraph(), settings:
            new Dictionary<string, string> { ["Speech:OpenAI:ApiKey"] = "simulated-key" });
        await using var cloud = graph.WithFakeCloud();
        await using var host = cloud.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<IAssistantSpeechClient>(speech);
            services.AddSingleton<IConversationAgentReader>(agent);
            services.AddSingleton<IConversationAgent>(agent);
            if (!exhausted) return;
            var original = services.Single(item => item.ImplementationType?.Name == "AssistantModuleLimitContributor");
            services.Remove(original);
            services.AddSingleton<IModuleLimitContributor>(new EmptyMonthlyBudget());
        }));
        using var owner = WhatsAppAttentionJourney.Client(host);
        using var visitor = WhatsAppAttentionJourney.Client(host);
        var (_, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        await EnableAssistantAsync(host.Services, tenantId);
        var number = WhatsAppAttentionJourney.NewNumberId();
        using var connected = await WhatsAppAttentionJourney.ConnectAsync(owner, number, Ct);
        Assert.Equal(HttpStatusCode.Created, connected.StatusCode);

        await using var org = host.Services.CreateAsyncScope();
        var services = org.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var db = services.GetRequiredService<ApplicationDbContext>();
        var attention = services.GetRequiredService<IWhatsAppAttentionService>();
        var settings = (await attention.GetAsync(Ct)).Value;
        Assert.True((await attention.SaveAsync(settings with
        {
            Customers = new(WhatsAppAttentionMode.Assistant, WhatsAppAttentionReturnRule.Never, null, settings.Customers.Version),
        }, Ct)).IsSuccess);
        var from = WhatsAppAttentionJourney.NewPhone();
        await WhatsAppAttentionJourney.ReceiveAsync(host, visitor, number, from, "Consulta anterior", Ct);
        var chatId = await db.Set<WhatsAppChat>().Where(row => row.WaId == from).Select(row => row.Id).SingleAsync(Ct);

        var (message, link) = await StageAudioAsync(services, db, chatId, tenantId);
        var work = new TranscribeWhatsAppChatAudio(tenantId, chatId, message.Id);
        var worker = services.GetRequiredService<IQueuedMessageConsumer<TranscribeWhatsAppChatAudio>>();
        Assert.True((await worker.ConsumeAsync(work with { TenantId = Guid.NewGuid() }, Ct)).IsSuccess);
        Assert.Equal(0, speech.Calls);
        Assert.True((await worker.ConsumeAsync(work, Ct)).IsSuccess);
        Assert.True((await worker.ConsumeAsync(work, Ct)).IsSuccess);
        Assert.Equal(exhausted ? 0 : 1, speech.Calls);

        var detail = await owner.GetFromJsonAsync<JsonElement>($"/api/organization/whatsapp/customers/conversations/{chatId:D}", Ct);
        var displayed = detail.GetProperty("messages").GetProperty("items").EnumerateArray().Single(row => row.GetProperty("id").GetGuid() == message.Id);
        if (unavailable || exhausted)
        {
            Assert.False(displayed.TryGetProperty("transcript", out _));
            Assert.True(displayed.GetProperty("transcriptionFailed").GetBoolean());
            var current = await db.Set<WhatsAppChat>().AsNoTracking().SingleAsync(row => row.Id == chatId, Ct);
            Assert.Equal(WhatsAppAttentionMode.Assistant, current.AttentionMode);
            Assert.Null(current.NeedsPersonAtUtc);
            Assert.False(detail.GetProperty("conversation").TryGetProperty("needsPerson", out _));
            var answer = await db.Set<WhatsAppAssistantAction>().AsNoTracking()
                .SingleAsync(row => row.ChatId == chatId && row.TurnId == message.Id, Ct);
            Assert.NotNull(answer.OutboxMessageId);
            Assert.Contains("No pudimos pasar este audio a texto", WhatsAppAssistantActionDetails.Read(answer.Details)?.Text);
            Assert.Equal(0, agent.Proposals);
        }
        else
        {
            Assert.False(displayed.TryGetProperty("transcriptionFailed", out _));
            Assert.Equal(Text, displayed.GetProperty("transcript").GetString());
            var history = await services.GetRequiredService<IWhatsAppAssistantTurnReader>()
                .ListHistoryAsync(chatId, message.Id, message.CreatedAtUtc.AddSeconds(-1), Ct);
            Assert.Contains(history, entry => entry.Id == message.Id && entry.Kind == Application.Models.Conversations.ConversationInputKind.Audio);
            var costs = await db.Set<AssistantFinancialCall>().AsNoTracking().SingleAsync(row => row.OperationId == link.Id, Ct);
            Assert.Equal(1_250L, costs.InputTokens);
            Assert.Equal(100L, costs.OutputTokens);
            Assert.Equal(0.0020625m, costs.Cost.Amount);
            Assert.False(costs.IsEstimated);
            var encrypted = await db.Database.SqlQuery<byte[]>($"""
                SELECT "Transcript" AS "Value" FROM tenant."WhatsAppChatMessages" WHERE "Id" = {message.Id}
                """).SingleAsync(Ct);
            Assert.DoesNotContain(Text, System.Text.Encoding.UTF8.GetString(encrypted), StringComparison.Ordinal);
            await AssertRetentionAsync(services, db, tenantId, message.Id, link);
        }
    }

    private static async Task AssertRetentionAsync(IServiceProvider services, ApplicationDbContext db, Guid tenantId,
        Guid messageId, WhatsAppChatFile link)
    {
        var nowUtc = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var expiredAtUtc = nowUtc.AddDays(-4000);
        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            await db.Database.ExecuteSqlAsync($"""
                UPDATE tenant."WhatsAppChatMessages" SET "CreatedAtUtc" = {expiredAtUtc} WHERE "Id" = {messageId}
                """, ct);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        var targets = await services.GetRequiredService<IWhatsAppChatRetentionRepository>()
            .ListOrganizationIdsWithExpiredChatsAsync(nowUtc, Ct);
        Assert.Contains(tenantId, targets);

        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            await db.Database.ExecuteSqlAsync($"""
                UPDATE tenant."WhatsAppChatFiles" SET "CreatedAtUtc" = {expiredAtUtc} WHERE "Id" = {link.Id}
                """, ct);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True((await services.GetRequiredService<IWhatsAppMessageRetentionService>().ClearExpiredOrganizationChatsAsync(Ct)).Value > 0);
        Assert.False(await db.Set<WhatsAppChatFile>().AnyAsync(row => row.Id == link.Id, Ct));
        Assert.False(await db.Set<StoredFile>().AnyAsync(row => row.Id == link.FileId && row.ReleasedAtUtc == null, Ct));
        var hasTranscript = await db.Database.SqlQuery<bool>($"""
            SELECT "Transcript" IS NOT NULL AS "Value" FROM tenant."WhatsAppChatMessages" WHERE "Id" = {messageId}
            """).SingleAsync(Ct);
        Assert.False(hasTranscript);
    }

    private static async Task<(WhatsAppChatMessage Message, WhatsAppChatFile Link)> StageAudioAsync(IServiceProvider services,
        ApplicationDbContext db, Guid chatId, Guid tenantId)
    {
        var nowUtc = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var bytes = Audio;
        await using var stream = new MemoryStream(bytes);
        var stored = await services.GetRequiredService<IFileStore>().PutAsync(new FileObject(Guid.NewGuid(), "audio/ogg", bytes.Length,
            FileJournal.Category, tenantId), stream, Ct);
        var file = StoredFile.Create(new StoredFileData(WhatsAppChatMediaPolicy.Use, stored.StorageKey, null, "audio.ogg",
            "audio/ogg", bytes.Length, Convert.ToHexStringLower(SHA256.HashData(bytes)), null, null), nowUtc);
        var message = WhatsAppChatMessage.Inbound(chatId, "wamid.audio." + Guid.NewGuid().ToString("N"), null, WhatsAppMediaKind.Audio, nowUtc);
        var link = WhatsAppChatFile.Inbound(message, "fake-media", "audio/ogg", null, null);
        link.Store(file.Id);
        Assert.True((await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            var chat = await services.GetRequiredService<IWhatsAppChatRepository>().GetByIdForUpdateAsync(chatId, ct);
            chat!.RecordInbound(nowUtc, null);
            db.AddRange(file, message, link);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct)).IsSuccess);
        return (message, link);
    }

    private static async Task EnableAssistantAsync(IServiceProvider root, Guid tenantId)
    {
        await using var scope = root.CreateAsyncScope();
        var services = scope.ServiceProvider;
        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            services.GetRequiredService<ITenantFeatureRepository>().Add(TenantFeature.Create(tenantId, "assistant", true, TenantFeatureSource.Manual, null).Value);
            services.GetRequiredService<ISecurityEventRepository>().Add(SecurityEvent.ForTenantFeatures(AuditActorKind.System,
                Guid.Empty, tenantId, "Prueba de audio del chat", services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime));
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
    }

    private sealed class Speech(bool unavailable) : IAssistantSpeechClient
    {
        internal int Calls { get; private set; }
        public bool CanTranscribe(string mediaType) => mediaType == "audio/ogg";

        public async Task<AssistantChannelProviderResponse> TranscribeAsync(Stream audio, string mediaType, CancellationToken cancellationToken)
        {
            Calls++;
            Assert.Equal("audio/ogg", mediaType);
            using var contents = new MemoryStream();
            await audio.CopyToAsync(contents, cancellationToken);
            Assert.Equal(Audio, contents.ToArray());
            return unavailable ? new(null, null, AssistantErrors.ProviderUncertainCode)
                : new(Text, new AssistantCallUsage(1_250, 100, 0, 0, 0, 0, 0, CacheBreakdownComplete: true), null);
        }
    }

    private sealed class EmptyMonthlyBudget : IModuleLimitContributor
    {
        public IReadOnlyList<ModuleLimitDefinition> Limits { get; } = [new("assistant.monthlyBudget", ModuleLimitKind.Amount, null, null)];

        public Task<ModuleLimitValue> ReadPlatformMaximumAsync(string key, CancellationToken cancellationToken) =>
            Task.FromResult(new ModuleLimitValue(null, new Money(0m, CurrencyCode.Create(AssistantContractPolicy.BillingCurrency).Value)));
    }
}

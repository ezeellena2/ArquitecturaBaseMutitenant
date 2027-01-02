using Microsoft.Extensions.DependencyInjection.Extensions;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Application.Models.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Tools;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;

/// <summary>En Internos se consulta como la cuenta vinculada, sin marcar visto ni devolver una respuesta sustituida.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class HelpdeskLinkedQuestionTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private const string Question = "¿Qué me respondió Soporte?";

    [Fact]
    public async Task A_linked_employee_can_recover_only_a_still_visible_answer_in_a_new_scope()
    {
        var state = new Simulation();
        using var installed = HelpdeskTestHost.Installed(factory);
        using var host = installed.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Assistant:Channel:PersonQuestionsEnabled", "true");
            builder.ConfigureTestServices(services =>
            {
                services.TryAddScoped<WhatsAppLinkedQuestionRequester>();
                services.AddSingleton(state);
                services.RemoveAll<ILinkedPersonTurnSource>();
                services.AddScoped<ILinkedPersonTurnSource, SimulatedTurn>();
            });
        });
        using var client = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var account = await AccountJourney.RegisterAsync(host, client, Ct);
        var tenant = await HelpdeskRequestPersistenceTests.EnableAsync(host, client, account, "Mis consultas");
        await AssistantTestData.EnableAsync(factory, tenant);
        await WhatsAppAttentionJourney.EnableAsync(host, tenant, Ct);
        var channel = await WhatsAppQueryCountSeed.SeedChannelAsync(factory, tenant);

        await using var parent = host.Services.CreateAsyncScope();
        var services = parent.ServiceProvider;
        using var organization = services.GetRequiredService<ITenantScope>().Enter(tenant);
        var scope = services.GetRequiredService<ILinkedAccountScope>();
        var seed = await scope.RunForLinkedAccountAsync<IServiceProvider, WhatsAppAssistantGrant>(account.UserId, async (inner, token) =>
        {
            await AssistantExecutionActorTests.AcceptNoticeAsync(inner);
            var request = await HelpdeskReplyReaderTests.SeedAsync(inner, account.UserId, HelpdeskVisibility.Private);
            state.Request = request.Id;
            var chatId = await PrepareAsync(inner, account.UserId, request.AuthorPeriodId!.Value, channel.Id, state, token);
            var row = await inner.GetRequiredService<IWhatsAppAssistantAccessReader>().FindAsync(chatId, token);
            return Result.Success(Assert.IsType<WhatsAppAssistantAccessRow>(row).Grant);
        }, Ct);
        Assert.True(seed.IsSuccess, seed.Error.Code);
        var grant = seed.Value;
        var admission = await scope.RunForLinkedAccountAsync<WhatsAppLinkedQuestionRequester, LinkedPersonTurn>(account.UserId,
            (channel, token) => channel.AskAsync(grant, state.Message, token), Ct);
        Assert.True(admission.IsSuccess, admission.Error.Code);
        var turn = admission.Value;
        Task<Result<LinkedPersonAnswer>> ReadAsync() =>
            scope.RunForLinkedAccountAsync<WhatsAppLinkedQuestionRequester, LinkedPersonAnswer>(account.UserId,
                (channel, token) => channel.ReadAsync(turn, token), Ct);

        var answer = await ReadAsync();
        Assert.True(answer.IsSuccess, answer.Error.Code);
        Assert.Equal("Editada", answer.Value.Text);

        await using var other = host.Services.CreateAsyncScope();
        using var sameOrganization = other.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenant);
        var db = other.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Equal(1, await db.Set<HelpdeskParticipant>().Where(row => row.RequestId == state.Request)
            .Select(row => row.SeenRevision).SingleAsync(Ct));
        var saved = await other.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async token =>
        {
            var current = await db.Set<HelpdeskMessage>().SingleAsync(m => m.RequestId == state.Request && m.Text == "Editada", token);
            var now = other.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
            Assert.True(current.SyncText("Reemplazada", now));
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess);
        // Conserva el permiso y cambió el contenido: no sale el texto, y tampoco se dice que perdió el acceso.
        var replaced = await ReadAsync();
        Assert.Equal((LinkedPersonAnswerState.Changed, null), (replaced.Value.State, replaced.Value.Text));
        Assert.Equal(1, state.Admissions);
        Assert.Equal(2, state.Reads);
    }

    private static async Task<Guid> PrepareAsync(IServiceProvider services, Guid user, Guid period, Guid channel,
        Simulation state, CancellationToken ct)
    {
        var db = services.GetRequiredService<ApplicationDbContext>();
        var now = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var phone = WhatsAppQueryCountSeed.NewPhone();
        var method = LoginMethod.CreatePhone(user, phone);
        method.Verify(now.AddMinutes(-3));
        var chat = WhatsAppChat.ForMember(channel, phone, user, now);
        var message = WhatsAppChatMessage.Inbound(chat.Id, "wamid." + Guid.NewGuid().ToString("N"), Question, null, now);
        chat.RecordInbound(now, Question);
        var setup = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async token =>
        {
            var platform = await db.Set<AssistantPlatformSettings>().SingleAsync(token);
            var settings = AssistantOrganizationSettings.Create();
            settings.Update(settings.Mode, platform.DefaultModelId, platform.Effort, settings.DailyMessageLimit,
                null, settings.RetentionDays, employeeWhatsAppEnabled: true);
            db.AddRange(settings, method, chat, message, WhatsAppMemberAssistantAccess.Allow(user, period, method, "v1", now.AddMinutes(-1)));
            return Result.Success();
        }, CommitPolicy.OnSuccess, ct);
        Assert.True(setup.IsSuccess);
        state.Message = message.Id;
        return chat.Id;
    }

    private sealed class Simulation
    {
        internal Guid Request { get; set; }
        internal Guid Message { get; set; }
        internal LinkedPersonReply? Saved { get; set; }
        internal int Admissions { get; set; }
        internal int Reads { get; set; }
    }

    private sealed class SimulatedTurn(Simulation state, AssistantToolCatalog catalog, WhatsAppAssistantAccessGuard access)
        : ILinkedPersonTurnSource
    {
        public async Task<bool> IsCurrentAsync(ExecutionActor actor, LinkedPersonOrigin origin, CancellationToken ct) =>
            actor.Channel == CapabilityChannel.WhatsApp && actor.TenantId is { } tenant && state.Message == origin.MessageId
            && await access.CheckAsync(origin.ChatId, actor.OwnerUserId, new(tenant, origin.ChatId, actor.OwnerUserId,
                origin.PeriodId, origin.PhoneId, origin.AllowedAtUtc), ct) is not null;

        public async Task<Result<LinkedPersonTurn>> AdmitAsync(ExecutionActor actor, LinkedPersonQuestion question,
            IdempotentRequest request, CancellationToken ct)
        {
            Assert.Equal(Question, question.Text);
            Assert.Equal(state.Message, request.Key);
            Assert.Equal(CapabilityChannel.WhatsApp, actor.Channel);
            state.Admissions++;
            var tool = catalog.Find("my_helpdesk_messages")!;
            Assert.True(await tool.IsAvailableAsync(ct));
            var result = await tool.ExecuteAsync(JsonSerializer.SerializeToElement(new { id = state.Request }), ct);
            Assert.True(result.IsSuccess, result.Error.Code);
            var data = Assert.IsType<AssistantCapabilityProjectionToolData>(result.Value);
            var items = JsonSerializer.SerializeToElement(data.Data, JsonSerializerOptions.Web).GetProperty("items");
            Assert.Equal(5, items.GetArrayLength());
            var requirement = Assert.IsType<AssistantReadRequirement>(data.Requirement);
            Assert.NotNull(requirement.Recheck);
            var receipt = new LinkedPersonTurn(actor.TenantId!.Value, actor.OwnerUserId, question.Origin, request.Key,
                Guid.NewGuid(), Guid.NewGuid());
            state.Saved = new(receipt, new(LinkedPersonAnswerState.Complete, items[0].GetProperty("text").GetString()), [requirement]);
            return receipt;
        }

        public Task<LinkedPersonReply?> FindAsync(ExecutionActor actor, Guid turnId, CancellationToken ct)
        {
            state.Reads++;
            return Task.FromResult(state.Saved is { Receipt: var receipt } && receipt.TurnId == turnId
                && receipt.AccountId == actor.OwnerUserId && receipt.TenantId == actor.TenantId ? state.Saved : null);
        }
    }
}

using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

[Collection(ApiTestGroup.Name)]
public sealed class WhatsAppAssistantTurnTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_turn_copies_once_the_expiry_refunds_once_and_manual_attention_returns_a_private_draft()
    {
        var model = new FakeAgent();
        await using var graphHost = WhatsAppAttentionJourney.Host(factory, new FakeGraph());
        await using var cloudHost = graphHost.WithFakeCloud();
        await using var host = cloudHost.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<IConversationAgent>(model);
            services.AddSingleton<IConversationAgentReader>(model);
        }));
        using var owner = WhatsAppAttentionJourney.Client(host);
        var (_, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        await EnableAssistantAsync(host.Services, tenantId);
        var number = WhatsAppAttentionJourney.NewNumberId();
        using var connected = await WhatsAppAttentionJourney.ConnectAsync(owner, number, Ct);
        Assert.Equal(HttpStatusCode.Created, connected.StatusCode);

        await using var organization = host.Services.CreateAsyncScope();
        var services = organization.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var db = services.GetRequiredService<ApplicationDbContext>();
        var attention = services.GetRequiredService<IWhatsAppAttentionService>();
        var existing = (await attention.GetAsync(Ct)).Value;
        Assert.True((await attention.SaveAsync(existing with
        {
            Customers = new(WhatsAppAttentionMode.Assistant, WhatsAppAttentionReturnRule.Never, null, existing.Customers.Version),
        }, Ct)).IsSuccess);

        using var visitor = WhatsAppAttentionJourney.Client(host);
        var phone = WhatsAppAttentionJourney.NewPhone();
        await WhatsAppAttentionJourney.ReceiveAsync(host, visitor, number, phone, "Consulta", Ct);
        var chat = await db.Set<WhatsAppChat>().AsNoTracking().SingleAsync(row => row.WaId == phone, Ct);
        var worker = services.GetRequiredService<IQueuedMessageConsumer<RunWhatsAppAssistantTurn>>();
        var (stale, message) = await TieInboundTimesAsync(services, tenantId, chat.Id);
        var unprioritized = await services.GetRequiredService<IWhatsAppAssistantTurnReader>()
            .ListHistoryAsync(chat.Id, Guid.Empty, message.DueAtUtc - WhatsAppChatBase.Window, Ct);
        Assert.Equal(stale.MessageId, unprioritized.First(row => row.IsIncoming).Id);
        Assert.True((await worker.ConsumeAsync(stale, Ct)).IsSuccess);
        Assert.Equal(0, model.Proposals);
        Assert.True((await worker.ConsumeAsync(message with { DueAtUtc = message.DueAtUtc.AddTicks(1) }, Ct)).IsSuccess);
        Assert.True((await worker.ConsumeAsync(message, Ct)).IsSuccess);
        Assert.Equal(1, model.Proposals);
        Assert.Equal(message.MessageId, model.LastTurn!.Messages.Last(row => row.IsIncoming).Id);
        var action = await db.Set<WhatsAppAssistantAction>().AsNoTracking().SingleAsync(row => row.ChatId == chat.Id, Ct);
        Assert.Equal(message.MessageId, action.TurnId);
        Assert.Equal("Respuesta configurada", WhatsAppAssistantActionDetails.Read(action.Details)?.Text);
        Assert.NotNull(action.QuotaPurpose);
        Assert.Null(action.ProviderAttemptAtUtc);
        var receipt = Assert.IsType<Guid>(action.OutboxMessageId);
        await using (var foreign = await RuntimeRoleConnection.OpenAsync(factory.RuntimeConnectionString, Guid.NewGuid(), Ct))
        {
            await using var query = new NpgsqlCommand("""
                SELECT count(*) FROM tenant."WhatsAppAssistantActions"
                """, foreign);
            Assert.Equal(0L, await query.ExecuteScalarAsync(Ct));
        }

        var dispatch = services.GetRequiredService<IOutboxDispatchService>();
        var outgoing = db.Set<WhatsAppChatMessage>().Where(row => row.ChatId == chat.Id && row.OutboxMessageId != null);
        var beforeExpiry = await outgoing.CountAsync(Ct);
        var expiry = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        Assert.True((await dispatch.RecordExpiredAsync("whatsapp", receipt, expiry, Ct)).IsSuccess);
        Assert.True((await dispatch.RecordExpiredAsync("whatsapp", receipt, expiry, Ct)).IsSuccess);
        var consolidated = await db.Set<WhatsAppAssistantAction>().AsNoTracking().SingleAsync(row => row.Id == action.Id, Ct);
        Assert.NotNull(consolidated.QuotaReleasedAtUtc);
        Assert.Null(consolidated.ProviderAttemptAtUtc);
        var afterExpiry = await db.Set<WhatsAppChat>().AsNoTracking().SingleAsync(row => row.Id == chat.Id, Ct);
        Assert.Equal(WhatsAppAttentionMode.Assistant, afterExpiry.AttentionMode);
        Assert.Null(afterExpiry.NeedsPersonAtUtc);
        Assert.Equal(beforeExpiry, await outgoing.CountAsync(Ct));

        var path = $"/api/organization/whatsapp/customers/conversations/{chat.Id:D}";
        using var taken = await owner.PostAsync($"{path}/take", null, Ct);
        Assert.Equal(HttpStatusCode.OK, taken.StatusCode);
        await WhatsAppAttentionJourney.ReceiveAsync(host, visitor, number, phone, "Otra consulta", Ct);
        var inPerson = await db.Set<WhatsAppChat>().AsNoTracking().SingleAsync(row => row.Id == chat.Id, Ct);
        Assert.Equal(WhatsAppAttentionMode.Person, inPerson.AttentionMode);
        var draft = Burst(tenantId, inPerson, manual: true);
        Assert.True((await worker.ConsumeAsync(draft, Ct)).IsSuccess);
        var detail = await owner.GetFromJsonAsync<JsonElement>(path, Ct);
        Assert.Equal(draft.MessageId, detail.GetProperty("assistantDraft").GetProperty("sourceMessageId").GetGuid());
        Assert.Equal("Te puedo ayudar.", detail.GetProperty("assistantDraft").GetProperty("text").GetString());
        var messageRow = detail.GetProperty("messages").GetProperty("items").EnumerateArray()
            .Single(row => row.GetProperty("id").GetGuid() == action.MessageId);
        Assert.Equal(action.Id, messageRow.GetProperty("assistantActionId").GetGuid());
        Assert.Equal("Asistente", messageRow.GetProperty("assistantName").GetString());

        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            var count = await db.Database.ExecuteSqlAsync($"""
                UPDATE tenant."WhatsAppAssistantActions" SET "DecidedAtUtc" = "DecidedAtUtc" - interval '4000 days'
                WHERE "TenantId" = {tenantId} AND "ChatId" = {chat.Id} AND "TurnId" = {draft.MessageId}
                """, ct);
            Assert.Equal(1, count);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        var expired = await owner.GetFromJsonAsync<JsonElement>(path, Ct);
        Assert.True(!expired.TryGetProperty("assistantDraft", out var suggestion) || suggestion.ValueKind == JsonValueKind.Null);
    }

    public enum AgentChange { Queued, BeforeProvider, DuringProvider, ProfileChanged, KnowledgeChanged }

    [Theory]
    [InlineData(AgentChange.Queued)]
    [InlineData(AgentChange.BeforeProvider)]
    [InlineData(AgentChange.DuringProvider)]
    [InlineData(AgentChange.ProfileChanged)]
    [InlineData(AgentChange.KnowledgeChanged)]
    public async Task Changing_a_secondary_keeps_automatic_attention_and_never_copies_its_reply_to_the_primary(AgentChange moment)
    {
        var model = new FakeAgent { Change = moment };
        await using var graphHost = WhatsAppAttentionJourney.Host(factory, new FakeGraph());
        await using var cloudHost = graphHost.WithFakeCloud();
        await using var host = cloudHost.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<IConversationAgent>(model);
            services.AddSingleton<IConversationAgentReader>(model);
        }));
        using var owner = WhatsAppAttentionJourney.Client(host);
        var (_, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        await EnableAssistantAsync(host.Services, tenantId);
        var number = WhatsAppAttentionJourney.NewNumberId();
        using var connected = await WhatsAppAttentionJourney.ConnectAsync(owner, number, Ct);
        Assert.Equal(HttpStatusCode.Created, connected.StatusCode);

        await using var organization = host.Services.CreateAsyncScope();
        var services = organization.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var db = services.GetRequiredService<ApplicationDbContext>();
        var attention = services.GetRequiredService<IWhatsAppAttentionService>();
        var settings = (await attention.GetAsync(Ct)).Value;
        Assert.True((await attention.SaveAsync(settings with
        {
            Customers = new(WhatsAppAttentionMode.Assistant, WhatsAppAttentionReturnRule.Never, null, settings.Customers.Version),
        }, Ct)).IsSuccess);

        using var visitor = WhatsAppAttentionJourney.Client(host);
        var phone = WhatsAppAttentionJourney.NewPhone();
        await WhatsAppAttentionJourney.ReceiveAsync(host, visitor, number, phone, "Consulta inicial", Ct);
        var chat = await db.Set<WhatsAppChat>().AsNoTracking().SingleAsync(row => row.WaId == phone, Ct);
        var queued = Burst(tenantId, chat) with { AgentId = model.SecondaryId };
        var worker = services.GetRequiredService<IQueuedMessageConsumer<RunWhatsAppAssistantTurn>>();

        Assert.True((await worker.ConsumeAsync(queued, Ct)).IsSuccess);
        Assert.True((await worker.ConsumeAsync(queued, Ct)).IsSuccess);
        Assert.Equal(1, model.Proposals);
        var stored = await db.Set<WhatsAppChat>().AsNoTracking().SingleAsync(row => row.Id == chat.Id, Ct);
        Assert.Equal(WhatsAppAttentionMode.Assistant, stored.AttentionMode);
        Assert.Null(stored.AssistantBurstMessageId);
        Assert.Null(stored.NeedsPersonAtUtc);

        var expectedMessageId = queued.MessageId;
        if (moment is AgentChange.DuringProvider or AgentChange.ProfileChanged or AgentChange.KnowledgeChanged)
        {
            Assert.Equal(model.SecondaryId, model.LastTurn!.AgentId);
            Assert.False(await db.Set<WhatsAppAssistantAction>().AnyAsync(row => row.ChatId == chat.Id, Ct));
            Assert.False(await db.Set<WhatsAppUnansweredTopic>().AnyAsync(Ct));
            await WhatsAppAttentionJourney.ReceiveAsync(host, visitor, number, phone, "Consulta siguiente", Ct);
            stored = await db.Set<WhatsAppChat>().AsNoTracking().SingleAsync(row => row.Id == chat.Id, Ct);
            var next = Burst(tenantId, stored);
            Assert.True((await worker.ConsumeAsync(next, Ct)).IsSuccess);
            Assert.Equal(2, model.Proposals);
            expectedMessageId = next.MessageId;
        }

        Assert.Equal(model.PrimaryId, model.LastTurn!.AgentId);
        var action = await db.Set<WhatsAppAssistantAction>().AsNoTracking().SingleAsync(row => row.ChatId == chat.Id, Ct);
        Assert.Equal(model.PrimaryId, action.AgentId);
        Assert.Equal(expectedMessageId, action.TurnId);
        Assert.NotNull(action.OutboxMessageId);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Exhausted_retries_offer_help_once_but_a_rejected_mixed_offer_stays_silent(bool mixedOffer)
    {
        var model = new FakeAgent { Change = AgentChange.Queued, MixedOffer = mixedOffer };
        await using var graphHost = WhatsAppAttentionJourney.Host(factory, new FakeGraph());
        await using var cloudHost = graphHost.WithFakeCloud();
        await using var host = cloudHost.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<IConversationAgent>(model);
            services.AddSingleton<IConversationAgentReader>(model);
        }));
        using var owner = WhatsAppAttentionJourney.Client(host);
        var (_, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        await EnableAssistantAsync(host.Services, tenantId);
        var number = WhatsAppAttentionJourney.NewNumberId();
        using var connected = await WhatsAppAttentionJourney.ConnectAsync(owner, number, Ct);
        Assert.Equal(HttpStatusCode.Created, connected.StatusCode);

        await using var organization = host.Services.CreateAsyncScope();
        var services = organization.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var db = services.GetRequiredService<ApplicationDbContext>();
        var attention = services.GetRequiredService<IWhatsAppAttentionService>();
        var settings = (await attention.GetAsync(Ct)).Value;
        Assert.True((await attention.SaveAsync(settings with
        {
            Customers = new(WhatsAppAttentionMode.Assistant, WhatsAppAttentionReturnRule.Never, null, settings.Customers.Version),
        }, Ct)).IsSuccess);

        using var visitor = WhatsAppAttentionJourney.Client(host);
        var phone = WhatsAppAttentionJourney.NewPhone();
        await WhatsAppAttentionJourney.ReceiveAsync(host, visitor, number, phone, "Consulta inicial", Ct);
        var chat = await db.Set<WhatsAppChat>().AsNoTracking().SingleAsync(row => row.WaId == phone, Ct);
        var queued = Burst(tenantId, chat) with { AgentId = model.SecondaryId };

        var worker = services.GetRequiredService<IQueuedMessageConsumer<RunWhatsAppAssistantTurn>>();
        if (mixedOffer)
        {
            Assert.True((await worker.ConsumeAsync(queued, Ct)).IsSuccess);
            Assert.True((await worker.ConsumeAsync(queued, Ct)).IsSuccess);
            var automatic = await db.Set<WhatsAppChat>().AsNoTracking().SingleAsync(row => row.Id == chat.Id, Ct);
            Assert.Equal(WhatsAppAttentionMode.Assistant, automatic.AttentionMode);
            Assert.Null(automatic.NeedsPersonAtUtc);
            Assert.Null(automatic.AssistantBurstMessageId);
            Assert.False(await db.Set<WhatsAppAssistantAction>().AnyAsync(row => row.ChatId == chat.Id, Ct));
            Assert.Equal(1, model.Proposals);
            return;
        }

        await worker.GiveUpAsync(queued, Ct);
        await worker.GiveUpAsync(queued, Ct);

        Assert.Equal(0, model.Proposals);
        var stored = await db.Set<WhatsAppChat>().AsNoTracking().SingleAsync(row => row.Id == chat.Id, Ct);
        Assert.Equal(WhatsAppAttentionMode.Assistant, stored.AttentionMode);
        Assert.Null(stored.NeedsPersonAtUtc);
        Assert.Null(stored.AssistantBurstMessageId);
        var guidance = await db.Set<WhatsAppAssistantAction>().AsNoTracking().SingleAsync(row => row.ChatId == chat.Id, Ct);
        Assert.Equal(model.PrimaryId, guidance.AgentId);
        Assert.Equal(queued.MessageId, guidance.TurnId);
        Assert.NotEqual(nameof(ConversationActionKind.Handoff), guidance.Kind);
        Assert.NotNull(guidance.OutboxMessageId);
        Assert.Contains("No pude consultar ese dato", WhatsAppAssistantActionDetails.Read(guidance.Details)!.Text);
    }

    /// <summary>Un corte técnico no gasta ni pierde la ráfaga. Si vuelve con las 24 horas vencidas, la atiende una persona.</summary>
    [Fact]
    public async Task A_burst_waits_out_a_technical_cut_and_goes_back_to_people_once_its_window_closed()
    {
        var model = new FakeAgent();
        await using var graphHost = WhatsAppAttentionJourney.Host(factory, new FakeGraph());
        await using var cloudHost = graphHost.WithFakeCloud();
        await using var host = cloudHost.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<IConversationAgent>(model);
            services.AddSingleton<IConversationAgentReader>(model);
        }));
        using var owner = WhatsAppAttentionJourney.Client(host);
        var (_, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        await EnableAssistantAsync(host.Services, tenantId);
        var number = WhatsAppAttentionJourney.NewNumberId();
        using var connected = await WhatsAppAttentionJourney.ConnectAsync(owner, number, Ct);
        Assert.Equal(HttpStatusCode.Created, connected.StatusCode);

        await using var organization = host.Services.CreateAsyncScope();
        var services = organization.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var db = services.GetRequiredService<ApplicationDbContext>();
        var attention = services.GetRequiredService<IWhatsAppAttentionService>();
        var settings = (await attention.GetAsync(Ct)).Value;
        Assert.True((await attention.SaveAsync(settings with
        {
            Customers = new(WhatsAppAttentionMode.Assistant, WhatsAppAttentionReturnRule.Never, null, settings.Customers.Version),
        }, Ct)).IsSuccess);
        using var visitor = WhatsAppAttentionJourney.Client(host);
        var phone = WhatsAppAttentionJourney.NewPhone();
        await WhatsAppAttentionJourney.ReceiveAsync(host, visitor, number, phone, "Consulta", Ct);
        var chat = await db.Set<WhatsAppChat>().AsNoTracking().SingleAsync(row => row.WaId == phone, Ct);
        var burst = Burst(tenantId, chat);

        var configuration = services.GetRequiredService<Microsoft.Extensions.Configuration.IConfiguration>();
        var work = services.GetRequiredService<IOrganizationTurnWork<RunWhatsAppAssistantTurns>>();
        var worker = services.GetRequiredService<IQueuedMessageConsumer<RunWhatsAppAssistantTurn>>();
        var later = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime.AddHours(1);
        configuration["FeatureManagement:whatsapp"] = "false";
        Assert.Null(await work.ClaimNextDueAsync(later, later.AddMinutes(5), Ct));
        await Assert.ThrowsAsync<InvalidOperationException>(() => worker.ConsumeAsync(burst, Ct));
        var held = await db.Set<WhatsAppChat>().AsNoTracking().SingleAsync(row => row.Id == chat.Id, Ct);
        Assert.Equal((chat.AssistantBurstMessageId, chat.NextAttemptAtUtc, 0), (held.AssistantBurstMessageId, held.NextAttemptAtUtc, held.Attempts));

        configuration["FeatureManagement:whatsapp"] = "true";
        var closed = chat.LastInboundAtUtc!.Value - WhatsAppChatBase.Window;
        await db.Set<WhatsAppChat>().Where(row => row.Id == chat.Id)
            .ExecuteUpdateAsync(update => update.SetProperty(row => row.LastInboundAtUtc, closed), Ct);
        Assert.True((await worker.ConsumeAsync(burst, Ct)).IsSuccess);
        Assert.True((await worker.ConsumeAsync(burst, Ct)).IsSuccess);
        var returned = await db.Set<WhatsAppChat>().AsNoTracking().SingleAsync(row => row.Id == chat.Id, Ct);
        Assert.Equal(burst.MessageId, returned.WaitingAfterPauseMessageId);
        Assert.NotNull(returned.WaitsForPersonSince(assistantAttends: true));
        Assert.Null(returned.AssistantBurstMessageId);
        Assert.Null(returned.AssigneeUserId);
        Assert.Equal(WhatsAppAttentionMode.Assistant, returned.AttentionMode);
        Assert.Equal(0, model.Proposals);
        Assert.False(await db.Set<WhatsAppAssistantAction>().AnyAsync(row => row.ChatId == chat.Id, Ct));
    }

    public enum BurstOutcome { Reply, Failure, Retryable, MixedOffer, GiveUp, Exhausted }

    [Theory]
    [InlineData("Otra consulta", false, BurstOutcome.Reply)]
    [InlineData("Quiero cargar gastos y hablar con una persona", true, BurstOutcome.Reply)]
    [InlineData("Quiero cargar gastos y hablar con una persona", true, BurstOutcome.Failure)]
    [InlineData("Quiero cargar gastos y hablar con una persona", true, BurstOutcome.Retryable)]
    [InlineData("Quiero cargar gastos y hablar con una persona", true, BurstOutcome.MixedOffer)]
    [InlineData("Quiero cargar gastos y hablar con una persona", true, BurstOutcome.GiveUp)]
    [InlineData("Quiero cargar gastos y hablar con una persona", true, BurstOutcome.Exhausted)]
    [InlineData("Quiero cargar gastos y no quiero hablar con una persona", false, BurstOutcome.Reply)]
    [InlineData("El ejemplo dice «Quiero cargar gastos y hablar con una persona»", false, BurstOutcome.Reply)]
    public async Task A_burst_that_fails_for_good_while_a_new_message_arrives_leaves_the_new_burst_to_be_answered(
        string input, bool requestsPerson, BurstOutcome outcome)
    {
        var model = new FakeAgent { Outcome = outcome };
        await using var graphHost = WhatsAppAttentionJourney.Host(factory, new FakeGraph());
        await using var cloudHost = graphHost.WithFakeCloud();
        await using var host = cloudHost.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<IConversationAgent>(model);
            services.AddSingleton<IConversationAgentReader>(model);
        }));
        using var owner = WhatsAppAttentionJourney.Client(host);
        var (_, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        await EnableAssistantAsync(host.Services, tenantId);
        var number = WhatsAppAttentionJourney.NewNumberId();
        using var connected = await WhatsAppAttentionJourney.ConnectAsync(owner, number, Ct);
        Assert.Equal(HttpStatusCode.Created, connected.StatusCode);

        await using var organization = host.Services.CreateAsyncScope();
        var services = organization.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var db = services.GetRequiredService<ApplicationDbContext>();
        var attention = services.GetRequiredService<IWhatsAppAttentionService>();
        var settings = (await attention.GetAsync(Ct)).Value;
        Assert.True((await attention.SaveAsync(settings with
        {
            Customers = new(WhatsAppAttentionMode.Assistant, WhatsAppAttentionReturnRule.Never, null, settings.Customers.Version),
        }, Ct)).IsSuccess);

        using var visitor = WhatsAppAttentionJourney.Client(host);
        var phone = WhatsAppAttentionJourney.NewPhone();
        await WhatsAppAttentionJourney.ReceiveAsync(host, visitor, number, phone, "Consulta", Ct);
        var first = await db.Set<WhatsAppChat>().AsNoTracking().SingleAsync(row => row.WaId == phone, Ct);

        // El turno reclama la ráfaga vieja (con un reloj adelantado, ya vencida) y la IA está llamándose.
        var work = services.GetRequiredService<IOrganizationTurnWork<RunWhatsAppAssistantTurns>>();
        var turn = new RunWhatsAppAssistantTurns(tenantId, Guid.NewGuid());
        var later = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime.AddHours(1);
        var claimed = Assert.IsType<OrganizationTurnItem>(await work.ClaimNextDueAsync(later, later.AddMinutes(5), Ct));
        Assert.Equal(first.Id, claimed.Id);
        Assert.Equal(first.AssistantBurstMessageId, claimed.Version);

        // Mientras tanto llega otro mensaje: la ráfaga es otra, con sus intentos en cero.
        await WhatsAppAttentionJourney.ReceiveAsync(host, visitor, number, phone, input, Ct);
        var fresh = await db.Set<WhatsAppChat>().AsNoTracking().SingleAsync(row => row.Id == first.Id, Ct);
        Assert.NotEqual(first.AssistantBurstMessageId, fresh.AssistantBurstMessageId);

        // La vieja falla: ni su espera ni su abandono tocan la nueva, y el chat no se deriva.
        await work.RecordRetryAsync(turn, claimed, later.AddMinutes(10), Ct);
        await work.RecordRetryAsync(turn, claimed, null, Ct);
        var kept = await db.Set<WhatsAppChat>().AsNoTracking().SingleAsync(row => row.Id == first.Id, Ct);
        Assert.Equal(fresh.AssistantBurstMessageId, kept.AssistantBurstMessageId);
        Assert.Equal(fresh.TurnDueAtUtc, kept.TurnDueAtUtc);
        Assert.Equal(0, kept.Attempts);
        Assert.Equal(fresh.NextAttemptAtUtc, kept.NextAttemptAtUtc);
        Assert.Null(kept.NeedsPersonAtUtc);
        Assert.False(await db.Set<WhatsAppAssistantAction>().AsNoTracking().AnyAsync(row => row.ChatId == first.Id, Ct));

        // Solo manda el pedido vigente, incluso si el modelo propone una respuesta equivocada o falla.
        var worker = services.GetRequiredService<IQueuedMessageConsumer<RunWhatsAppAssistantTurn>>();
        var pending = Burst(tenantId, kept);
        if (outcome == BurstOutcome.GiveUp)
            await worker.GiveUpAsync(pending, Ct);
        else if (outcome == BurstOutcome.Exhausted)
        {
            var active = new OrganizationTurnItem(kept.Id, 1) { Version = pending.MessageId, VersionAtUtc = pending.DueAtUtc };
            await work.RecordRetryAsync(turn, active, null, Ct);
        }
        else Assert.True((await worker.ConsumeAsync(pending, Ct)).IsSuccess);
        Assert.True((await worker.ConsumeAsync(pending, Ct)).IsSuccess);
        Assert.Equal(outcome is BurstOutcome.GiveUp or BurstOutcome.Exhausted ? 0 : 1, model.Proposals);
        if (model.Proposals != 0) Assert.Equal(kept.AssistantBurstMessageId, model.LastTurn!.Messages.Last(row => row.IsIncoming).Id);
        var final = await db.Set<WhatsAppChat>().AsNoTracking().SingleAsync(row => row.Id == first.Id, Ct);
        Assert.Null(final.AssistantBurstMessageId);
        Assert.Equal(requestsPerson ? WhatsAppAttentionMode.Person : WhatsAppAttentionMode.Assistant, final.AttentionMode);
        var action = await db.Set<WhatsAppAssistantAction>().AsNoTracking().SingleAsync(row => row.ChatId == first.Id, Ct);
        Assert.Equal(pending.MessageId, action.TurnId);
        Assert.Equal(requestsPerson ? nameof(ConversationActionKind.Handoff) : nameof(ConversationActionKind.ExactReply), action.Kind);
        Assert.Null(action.DefinitionId);
        if (requestsPerson)
        {
            Assert.Null(action.CaseId);
            Assert.Equal(WhatsAppNeedsPersonReason.RequestedPerson, final.NeedsPersonReason);
        }
    }

    private static RunWhatsAppAssistantTurn Burst(Guid tenantId, WhatsAppChat chat, bool manual = false) =>
        new(tenantId, chat.Id, Assert.IsType<Guid>(chat.AssistantBurstMessageId), Assert.IsType<DateTime>(chat.TurnDueAtUtc), manual);

    private static async Task<(RunWhatsAppAssistantTurn Stale, RunWhatsAppAssistantTurn Current)> TieInboundTimesAsync(
        IServiceProvider services, Guid tenantId, Guid chatId)
    {
        var chats = services.GetRequiredService<IWhatsAppChatRepository>();
        var nowUtc = StoredInstant.Truncate(services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime);
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            var locked = Assert.IsType<WhatsAppChat>(await chats.GetByIdForUpdateAsync(chatId, ct));
            var arrivedAtUtc = Assert.IsType<DateTime>(locked.LastInboundAtUtc);
            var incoming = new[] { NewInput("Horario", arrivedAtUtc), NewInput("Formas de pago", arrivedAtUtc) }
                .OrderByDescending(row => row.Id).ToArray();
            var claims = incoming.Select(row =>
            {
                chats.Add(row);
                locked.RecordInbound(arrivedAtUtc, row.Text);
                locked.ScheduleAssistantBurst(row.Id, nowUtc, traceParent: null, manual: false);
                return Burst(tenantId, locked);
            }).ToArray();
            return Result.Success((claims[0], claims[1]));
        }, CommitPolicy.OnSuccess, Ct);
        return saved.Value;

        WhatsAppChatMessage NewInput(string body, DateTime atUtc) =>
            WhatsAppChatMessage.Inbound(chatId, "wamid.tie." + Guid.NewGuid().ToString("N"), body, null, atUtc);
    }

    internal static async Task EnableAssistantAsync(IServiceProvider root, Guid tenantId)
    {
        await using var scope = root.CreateAsyncScope();
        var services = scope.ServiceProvider;
        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            services.GetRequiredService<ITenantFeatureRepository>().Add(TenantFeature.Create(tenantId, "assistant", true, TenantFeatureSource.Manual, null).Value);
            services.GetRequiredService<ISecurityEventRepository>().Add(SecurityEvent.ForTenantFeatures(AuditActorKind.System,
                Guid.Empty, tenantId, "Prueba de turno", services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime));
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
    }

    internal sealed class FakeAgent : IConversationAgent, IConversationAgentReader
    {
        private readonly Guid _caseId = Guid.NewGuid();
        private bool _secondaryRetired;

        internal Guid PrimaryId { get; } = Guid.NewGuid();
        internal Guid SecondaryId { get; } = Guid.NewGuid();
        internal AgentChange? Change { get; init; }
        internal StructuredMissingForm? MissingForm { get; init; }
        internal bool HandsOff { get; init; }
        internal bool MixedOffer { get; init; }
        internal BurstOutcome Outcome { get; init; }
        internal int Proposals { get; private set; }
        internal ConversationTurn? LastTurn { get; private set; }

        public Task<Result<ConversationProposal>> ProposeAsync(ConversationTurn turn, CancellationToken ct)
        {
            if (turn.AgentId == SecondaryId && Change == AgentChange.BeforeProvider)
            {
                _secondaryRetired = true;
                return Task.FromResult<Result<ConversationProposal>>(ConversationAgentErrors.NotFound);
            }
            Proposals++;
            LastTurn = turn;
            if (Outcome == BurstOutcome.Failure) return Task.FromResult<Result<ConversationProposal>>(ConversationAgentErrors.ProviderFailed);
            if (Outcome == BurstOutcome.Retryable) return Task.FromResult<Result<ConversationProposal>>(ConversationAgentErrors.Retryable);
            if (MixedOffer || Outcome == BurstOutcome.MixedOffer)
                return Task.FromResult<Result<ConversationProposal>>(Error.Conflict("Conversation.Agent.NoAction", "Mixed offer."));
            if (turn.AgentId == SecondaryId && Change == AgentChange.DuringProvider) _secondaryRetired = true;
            if (turn.AgentId == SecondaryId && Change is AgentChange.ProfileChanged or AgentChange.KnowledgeChanged)
                return Task.FromResult<Result<ConversationProposal>>(new ConversationProposal(
                    [new(null, ConversationActionKind.AnswerFromKnowledge, null, "El local abre a las nueve.", null, [], [])])
                {
                    UnansweredTopic = new(turn.TurnId, turn.ChannelConversationId, "Envíos", "¿Hacen envíos a Salta?"),
                });
            return Task.FromResult<Result<ConversationProposal>>(new ConversationProposal(
                [HandsOff ? new(_caseId, ConversationActionKind.Handoff, null, null, null, [], [])
                    : new(_caseId, ConversationActionKind.ExactReply, null, "Otro texto", null, [], [])], MissingForm));
        }

        public Task<Result<string>> SuggestReplyAsync(ConversationTurn turn, CancellationToken ct) =>
            Task.FromResult<Result<string>>("Te puedo ayudar.");

        public Task<Result<ConversationAgentConfig>> GetAsync(Guid? agentId, CancellationToken ct)
        {
            if (agentId == SecondaryId && (Change == AgentChange.Queued || _secondaryRetired))
                return Task.FromResult<Result<ConversationAgentConfig>>(ConversationAgentErrors.NotFound);
            var changed = agentId == SecondaryId && Proposals > 0;
            return Task.FromResult<Result<ConversationAgentConfig>>(new ConversationAgentConfig(new("Asistente", "", "", "", "", "", "Te paso con una persona."),
                [new(_caseId, "Consulta", "Respondé una consulta", ConversationCaseAudience.Both, ConversationInputKind.Any,
                    HandsOff ? new(ConversationActionKind.Handoff, null, null, null)
                        : new(ConversationActionKind.ExactReply, null, "Respuesta configurada", null), 0, true)],
                new(new(200, 2, 1, null), new(200, 2, 1, null)), changed && Change == AgentChange.ProfileChanged ? 2u : 1u, null,
                changed && Change == AgentChange.KnowledgeChanged ? 2u : null)
            { Identity = Change is null ? null : new(agentId ?? PrimaryId, "Asistente", agentId != SecondaryId, IsActive: true) });
        }

        public Task<Result> CheckCanTakeChatAsync(StructuredConversationInbox inbox, CancellationToken ct) => Task.FromResult(Result.Success());

        public Task<bool> HasMultipleActiveAsync(CancellationToken ct) => Task.FromResult(false);

        public Task<bool> LockActiveAsync(Guid agentId, CancellationToken ct) =>
            Task.FromResult(agentId == PrimaryId || agentId == SecondaryId && Change != AgentChange.Queued && !_secondaryRetired);

        public Task<Result<PagedResult<ConversationAgentIdentity>>> ListAsync(ConversationAgentListRequest request, CancellationToken ct) =>
            Task.FromResult<Result<PagedResult<ConversationAgentIdentity>>>(
                new PagedResult<ConversationAgentIdentity>([new(PrimaryId, "Asistente", IsPrimary: true, IsActive: true)], request.Page, request.PageSize, 1));

        public Task<Result<ConversationAgentFilterCounts>> CountAsync(string? search, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<ConversationAgentIdentity>> ReadIdentitiesAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<ConversationAgentIdentity>>([]);
    }
}

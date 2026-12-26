using System.Net;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Legal;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Legal;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

[Collection(ApiTestGroup.Name)]
public sealed class WhatsAppChatAttentionTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Incoming_chat_uses_the_configured_mode_and_taking_it_invalidates_the_turn_and_records_the_operator()
    {
        await using var host = WhatsAppAttentionJourney.Host(factory, new FakeGraph());
        using var owner = WhatsAppAttentionJourney.Client(host);
        var (account, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        await EnableAssistantAsync(host.Services, tenantId);
        var number = WhatsAppAttentionJourney.NewNumberId();
        using var connected = await WhatsAppAttentionJourney.ConnectAsync(owner, number, Ct);
        Assert.Equal(HttpStatusCode.Created, connected.StatusCode);

        await using var organization = host.Services.CreateAsyncScope();
        var services = organization.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var config = services.GetRequiredService<IWhatsAppAttentionService>();
        var initial = await config.GetAsync(Ct);
        Assert.Equal(new WhatsAppInboxAttentionSettings(WhatsAppAttentionMode.Person, WhatsAppAttentionReturnRule.Never, null, 0),
            initial.Value.Customers);
        var changed = initial.Value with
        {
            Customers = new(WhatsAppAttentionMode.Assistant, WhatsAppAttentionReturnRule.Idle, 30, 0),
        };
        var saved = await config.SaveAsync(changed, Ct);
        Assert.True(saved.IsSuccess);
        Assert.NotEqual(0u, saved.Value.Customers.Version);
        Assert.Equal("General.ConcurrencyConflict", (await config.SaveAsync(changed, Ct)).Error.Code);

        using var visitor = WhatsAppAttentionJourney.Client(host);
        var phone = WhatsAppAttentionJourney.NewPhone();
        await WhatsAppAttentionJourney.ReceiveAsync(host, visitor, number, phone, "Consulta", Ct);
        var db = services.GetRequiredService<ApplicationDbContext>();
        var chat = await db.Set<WhatsAppChat>().AsNoTracking().SingleAsync(row => row.WaId == phone, Ct);
        Assert.Equal(WhatsAppAttentionMode.Assistant, chat.AttentionMode);
        Assert.Equal(1, await db.Set<WhatsAppChatMessage>().CountAsync(message => message.ChatId == chat.Id, Ct));
        await ScheduleAsync(services, chat.Id);

        var path = $"/api/organization/whatsapp/customers/conversations/{chat.Id}";
        using var take = await WhatsAppAttentionJourney.PostAsync(owner, path + "/take", new { }, Ct);
        Assert.Equal(HttpStatusCode.OK, take.StatusCode);
        var taken = await db.Set<WhatsAppChat>().AsNoTracking().SingleAsync(row => row.Id == chat.Id, Ct);
        Assert.Equal(WhatsAppAttentionMode.Person, taken.AttentionMode);
        Assert.Equal(account.UserId, taken.AssigneeUserId);
        Assert.Null(taken.TurnDueAtUtc);
        var transition = await db.Set<WhatsAppChatModeChange>().AsNoTracking().SingleAsync(row => row.ChatId == chat.Id, Ct);
        Assert.Equal(WhatsAppAttentionMode.Assistant, transition.PreviousMode);
        Assert.Equal(WhatsAppAttentionMode.Person, transition.Mode);
        Assert.Equal(WhatsAppChatModeChangeReason.Manual, transition.Reason);
        Assert.Equal(account.UserId, transition.ChangedByUserId);

        await AssertOtherOrganizationCannotReadAsync();
        await DeleteActorAsync(services, tenantId, account.UserId);
        var forgotten = await db.Set<WhatsAppChatModeChange>().AsNoTracking()
            .SingleAsync(row => row.Id == transition.Id, Ct);
        Assert.Null(forgotten.ChangedByUserId);
        Assert.Equal(transition.ChangedAtUtc, forgotten.ChangedAtUtc);

        await AssertRetentionAsync(services, tenantId, forgotten.Id);
    }

    [Fact]
    public async Task Passing_an_assistant_chat_to_a_person_or_team_switches_to_manual_and_blocks_inflight_and_future_assistant_replies()
    {
        var model = new WhatsAppAssistantTurnTests.FakeAgent();
        await using var graphHost = WhatsAppAttentionJourney.Host(factory, new FakeGraph());
        await using var cloudHost = graphHost.WithFakeCloud();
        await using var host = cloudHost.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<IConversationAgent>(model);
            services.AddSingleton<IConversationAgentReader>(model);
        }));
        using var owner = WhatsAppAttentionJourney.Client(host);
        var (lucia, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        await EnableAssistantAsync(host.Services, tenantId);
        var number = WhatsAppAttentionJourney.NewNumberId();
        using var connected = await WhatsAppAttentionJourney.ConnectAsync(owner, number, Ct);
        Assert.Equal(HttpStatusCode.Created, connected.StatusCode);

        // Juan puede atender Clientes; Ventas es un equipo de Clientes.
        using var juanClient = WhatsAppAttentionJourney.Client(host);
        var juan = await AccountJourney.RegisterAsync(host, juanClient, Ct);
        var juanMemberId = await OrganizationJourney.AddActiveMemberAsync(host, tenantId, juan.UserId, Ct);
        Guid teamId;
        await using (var setupScope = host.Services.CreateAsyncScope())
        {
            var setupServices = setupScope.ServiceProvider;
            using var tenantScope = setupServices.GetRequiredService<ITenantScope>().Enter(tenantId);
            var dbSetup = setupServices.GetRequiredService<ApplicationDbContext>();
            var ownerRole = await dbSetup.Roles.AsNoTracking().SingleAsync(role => role.Name == SystemRoles.TenantAdmin, Ct);
            Assert.True((await setupServices.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
            {
                dbSetup.RoleAssignments.Add(RoleAssignment.Assign(juanMemberId, ownerRole.Id, RoleScope.Organization, null, null).Value);
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, Ct)).IsSuccess);
            var config = setupServices.GetRequiredService<IWhatsAppAttentionService>();
            var initial = (await config.GetAsync(Ct)).Value;
            Assert.True((await config.SaveAsync(initial with
            {
                Customers = new(WhatsAppAttentionMode.Assistant, WhatsAppAttentionReturnRule.Never, null, initial.Customers.Version),
            }, Ct)).IsSuccess);
            teamId = (await setupServices.GetRequiredService<IOrganizationWhatsAppTeamService>()
                .CreateAsync(new("Ventas", WhatsAppInbox.Customers, [juanMemberId], 15), Ct)).Value.Id;
        }

        // Caso 1: Lucía pasa a Juan un chat con una respuesta del Asistente ya encolada; esa respuesta no sale y el próximo mensaje no vuelve al Asistente.
        using var visitor = WhatsAppAttentionJourney.Client(host);
        var phonePerson = WhatsAppAttentionJourney.NewPhone();
        await WhatsAppAttentionJourney.ReceiveAsync(host, visitor, number, phonePerson, "Hola", Ct);
        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId, TenantKind.Business);
        var db = services.GetRequiredService<ApplicationDbContext>();
        var chat = await db.Set<WhatsAppChat>().AsNoTracking().SingleAsync(row => row.WaId == phonePerson, Ct);
        Assert.Equal(WhatsAppAttentionMode.Assistant, chat.AttentionMode);

        var worker = services.GetRequiredService<IQueuedMessageConsumer<RunWhatsAppAssistantTurn>>();
        Assert.True((await worker.ConsumeAsync(new(tenantId, chat.Id, Assert.IsType<Guid>(chat.AssistantBurstMessageId),
            Assert.IsType<DateTime>(chat.TurnDueAtUtc)), Ct)).IsSuccess);
        var action = await db.Set<WhatsAppAssistantAction>().AsNoTracking().SingleAsync(row => row.ChatId == chat.Id, Ct);
        var outboxId = Assert.IsType<Guid>(action.OutboxMessageId);
        var encrypted = await db.Set<OutboxMessage>().AsNoTracking().Where(row => row.Id == outboxId)
            .Select(row => row.EncryptedPayload).SingleAsync(Ct);
        var outbound = Assert.IsType<WhatsAppOutboundMessage>(
            JsonSerializer.Deserialize<WhatsAppOutboundMessage>(services.GetRequiredService<IPayloadProtector>().Unprotect(encrypted)));

        var chatBeforeTransfer = await db.Set<WhatsAppChat>().AsNoTracking().SingleAsync(row => row.Id == chat.Id, Ct);
        var basePath = $"/api/organization/whatsapp/customers/conversations/{chat.Id:D}";
        using var passedToPerson = await WhatsAppAttentionJourney.PostAsync(owner, basePath + "/transfer",
            new { memberId = juanMemberId, version = chatBeforeTransfer.Version }, Ct);
        Assert.Equal(HttpStatusCode.OK, passedToPerson.StatusCode);

        var afterPerson = await db.Set<WhatsAppChat>().AsNoTracking().SingleAsync(row => row.Id == chat.Id, Ct);
        Assert.Equal((WhatsAppAttentionMode.Person, (Guid?)juan.UserId, (DateTime?)null),
            (afterPerson.AttentionMode, afterPerson.AssigneeUserId, afterPerson.TurnDueAtUtc));
        var personTransition = await db.Set<WhatsAppChatModeChange>().AsNoTracking()
            .SingleAsync(row => row.ChatId == chat.Id, Ct);
        Assert.Equal((WhatsAppAttentionMode.Assistant, WhatsAppAttentionMode.Person, WhatsAppChatModeChangeReason.Manual, (Guid?)lucia.UserId),
            (personTransition.PreviousMode, personTransition.Mode, personTransition.Reason, personTransition.ChangedByUserId));

        // La respuesta del Asistente que ya estaba en camino no puede salir.
        var delivery = await services.GetRequiredService<IWhatsAppAssistantDeliveryService>()
            .BeginAsync(outboxId, outbound, chat.ChannelId, Ct);
        Assert.True(delivery.IsSuccess);
        Assert.False(delivery.Value);

        // El cliente escribe de nuevo: el chat sigue en atención manual y no agenda respuesta automática del Asistente.
        var proposalsBefore = model.Proposals;
        await WhatsAppAttentionJourney.ReceiveAsync(host, visitor, number, phonePerson, "¿Me respondés?", Ct);
        var afterReply = await db.Set<WhatsAppChat>().AsNoTracking().SingleAsync(row => row.Id == chat.Id, Ct);
        Assert.Equal(WhatsAppAttentionMode.Person, afterReply.AttentionMode);
        if (afterReply.AssistantBurstMessageId is { } nextMsg && afterReply.TurnDueAtUtc is { } nextDue)
        {
            Assert.False(afterReply.IsAssistantBurstCurrent(nextMsg, nextDue, manual: false));
            Assert.True((await worker.ConsumeAsync(new(tenantId, chat.Id, nextMsg, nextDue, Manual: false), Ct)).IsSuccess);
        }
        Assert.Equal(proposalsBefore, model.Proposals);

        // Devolverlo al Asistente sigue andando como antes.
        using var backToAssistant = await WhatsAppAttentionJourney.PostAsync(owner, basePath + "/attention/assistant-mode",
            new { pinned = false, version = afterReply.Version }, Ct);
        Assert.Equal(HttpStatusCode.OK, backToAssistant.StatusCode);
        var returned = await db.Set<WhatsAppChat>().AsNoTracking().SingleAsync(row => row.Id == chat.Id, Ct);
        Assert.Equal((WhatsAppAttentionMode.Assistant, (Guid?)null), (returned.AttentionMode, returned.AssigneeUserId));

        // Caso 2: Lucía pasa a un equipo un chat que atendía el Asistente; queda en atención manual esperando a una persona.
        var phoneTeam = WhatsAppAttentionJourney.NewPhone();
        await WhatsAppAttentionJourney.ReceiveAsync(host, visitor, number, phoneTeam, "Consulta ventas", Ct);
        var teamChat = await db.Set<WhatsAppChat>().AsNoTracking().SingleAsync(row => row.WaId == phoneTeam, Ct);
        Assert.Equal(WhatsAppAttentionMode.Assistant, teamChat.AttentionMode);
        using var passedToTeam = await WhatsAppAttentionJourney.PostAsync(owner,
            $"/api/organization/whatsapp/customers/conversations/{teamChat.Id:D}/transfer",
            new { teamId, version = teamChat.Version }, Ct);
        Assert.Equal(HttpStatusCode.OK, passedToTeam.StatusCode);

        var afterTeam = await db.Set<WhatsAppChat>().AsNoTracking().SingleAsync(row => row.Id == teamChat.Id, Ct);
        Assert.Equal((WhatsAppAttentionMode.Person, (Guid?)teamId, (Guid?)null, (DateTime?)null),
            (afterTeam.AttentionMode, afterTeam.TeamId, afterTeam.AssigneeUserId, afterTeam.TurnDueAtUtc));
        Assert.NotNull(afterTeam.WaitsForPersonSince(assistantAttends: true));
        var teamTransition = await db.Set<WhatsAppChatModeChange>().AsNoTracking()
            .SingleAsync(row => row.ChatId == teamChat.Id, Ct);
        Assert.Equal((WhatsAppAttentionMode.Assistant, WhatsAppAttentionMode.Person, WhatsAppChatModeChangeReason.Manual, (Guid?)lucia.UserId),
            (teamTransition.PreviousMode, teamTransition.Mode, teamTransition.Reason, teamTransition.ChangedByUserId));
    }

    private static Task<Result> ScheduleAsync(IServiceProvider services, Guid chatId) =>
        services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            var chat = await services.GetRequiredService<IWhatsAppChatRepository>().GetByIdForUpdateAsync(chatId, ct);
            Assert.NotNull(chat);
            Assert.True(chat.ScheduleAttentionTurn(services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime.AddSeconds(4)));
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);

    private static async Task EnableAssistantAsync(IServiceProvider root, Guid tenantId)
    {
        await using var scope = root.CreateAsyncScope();
        var services = scope.ServiceProvider;
        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            services.GetRequiredService<ITenantFeatureRepository>().Add(
                TenantFeature.Create(tenantId, "assistant", true, TenantFeatureSource.Manual, null).Value);
            services.GetRequiredService<ISecurityEventRepository>().Add(SecurityEvent.ForTenantFeatures(AuditActorKind.System,
                Guid.Empty, tenantId, "Modo de atención", services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime));
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
    }

    private async Task AssertOtherOrganizationCannotReadAsync()
    {
        await using var connection = await RuntimeRoleConnection.OpenAsync(factory.RuntimeConnectionString, Guid.NewGuid(), Ct);
        await using var command = new NpgsqlCommand("""
            SELECT (SELECT count(*) FROM tenant."WhatsAppChatModeChanges") +
                (SELECT count(*) FROM tenant."WhatsAppInboxAttention")
            """, connection);
        Assert.Equal(0L, await command.ExecuteScalarAsync(Ct));
    }

    private static async Task DeleteActorAsync(IServiceProvider services, Guid tenantId, Guid userId)
    {
        var participant = services.GetServices<IAccountDeletionParticipant>()
            .Single(value => value.GetType().Name == "WhatsAppAccountDeletionParticipant");
        var nowUtc = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var deleted = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            await participant.ExecuteAsync(new AccountDeletionContext(userId, nowUtc, tenantId, TenantKind.Business), ct);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(deleted.IsSuccess);
    }

    private static async Task AssertRetentionAsync(IServiceProvider services, Guid tenantId, Guid changeId)
    {
        var db = services.GetRequiredService<ApplicationDbContext>();
        var nowUtc = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var aged = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            var changed = await db.Set<WhatsAppChatModeChange>().Where(row => row.Id == changeId)
                .ExecuteUpdateAsync(setters => setters.SetProperty(row => row.ChangedAtUtc, nowUtc.AddDays(-91)), ct);
            return Result.Success(changed);
        }, CommitPolicy.OnSuccess, Ct);
        Assert.Equal(1, aged.Value);
        var discovered = await services.GetRequiredService<IWhatsAppChatRetentionRepository>()
            .ListOrganizationIdsWithExpiredChatsAsync(nowUtc, Ct);
        Assert.Contains(tenantId, discovered);
        var purged = await services.GetRequiredService<IWhatsAppMessageRetentionService>().ClearExpiredOrganizationChatsAsync(Ct);
        Assert.True(purged.IsSuccess);
        Assert.False(await db.Set<WhatsAppChatModeChange>().AnyAsync(row => row.Id == changeId, Ct));
    }
}

using System.Net;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Legal;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Legal;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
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

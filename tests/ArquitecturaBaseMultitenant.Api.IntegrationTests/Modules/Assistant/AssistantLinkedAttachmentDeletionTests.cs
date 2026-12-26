using System.Net;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;

/// <summary>
/// Un adjunto ligado a un mensaje no impide borrar ni vencer su conversación, y su archivo sale del almacén apenas se borra, sin esperar a la
/// limpieza diaria. Sus grabaciones también, y lo de otra conversación de la misma persona no se toca.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class AssistantLinkedAttachmentDeletionTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Organization_conversation_with_a_linked_attachment_is_deleted_and_expires()
    {
        using var client = AssistantTestData.Client(factory);
        var owner = await AccountJourney.RegisterAsync(factory, client, Ct);
        var tenant = await OrganizationJourney.StageAsync(factory, owner, "Linked attachments", Ct);
        await AccountJourney.AuthorizeAsync(client, "business", Ct, tenant);
        await AssistantTestData.EnableAsync(factory, tenant);
        await AssistantExecutionActorTests.AcceptNoticeAsync(client, "/api/organization/assistant/notice");
        var deleted = await AssistantTestData.ConversationAsync(factory, tenant, owner.UserId, Access.Business);
        var expired = await AssistantTestData.ConversationAsync(factory, tenant, owner.UserId, Access.Business);
        var cutoff = Now().AddDays(-30);
        string[] files = [await LinkAsync(tenant, deleted.Id, expiresAtUtc: null), await LinkAsync(tenant, expired.Id, cutoff)];
        string[] recordings = [await RecordAsync(tenant, deleted), await RecordAsync(tenant, expired)];

        using var response = await client.DeleteAsync($"/api/organization/assistant/conversations/{deleted.Id}?version={deleted.Version}", Ct);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        await AssistantReleasedFiles.AssertGoneAsync(factory.Services, files[0], recordings[0]);
        Assert.All([files[1], recordings[1]], key => Assert.True(AssistantReleasedFiles.IsStored(factory.Services, key)));
        using var scope = factory.Services.CreateScope();
        var services = scope.ServiceProvider;
        using var entered = services.GetRequiredService<ITenantScope>().Enter(tenant);
        var candidate = Assert.Single(await services.GetRequiredService<IAssistantRetentionRepository>().ListExpiredAsync(cutoff, null, Ct),
            row => row.Id == expired.Id);
        await PurgeAsync(services, candidate, cutoff);
        var db = services.GetRequiredService<ApplicationDbContext>();
        var conversations = new[] { deleted.Id, expired.Id };
        Assert.False(await db.Set<AssistantConversation>().AnyAsync(row => conversations.Contains(row.Id), Ct));
        Assert.False(await db.Set<AssistantMessage>().AnyAsync(row => conversations.Contains(row.ConversationId), Ct));
        Assert.False(await db.Set<AssistantAttachment>().AnyAsync(row => conversations.Contains(row.ConversationId), Ct));
        await AssistantReleasedFiles.AssertGoneAsync(factory.Services, files[1], recordings[1]);
    }

    [Fact]
    public async Task Platform_conversation_with_a_linked_attachment_is_deleted_and_expires()
    {
        using var client = AssistantTestData.Client(factory);
        var account = await AccountJourney.RegisterAsync(factory, client, Ct);
        await PlatformOperators.GrantAsync(factory.Services, account.UserId, PlatformOperators.All, Ct);
        await AccountJourney.AuthorizeAsync(client, "platform", Ct);
        await AssistantExecutionActorTests.AcceptNoticeAsync(client, "/api/platform/assistant/notice");
        var cutoff = Now().AddDays(-30);
        var (deleted, deletedFile) = await PlatformLinkAsync(account.UserId, expiresAtUtc: null);
        var (expired, expiredFile) = await PlatformLinkAsync(account.UserId, cutoff);

        using var response = await client.DeleteAsync($"/api/platform/assistant/conversations/{deleted.Id}?version={deleted.Version}", Ct);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        await AssistantReleasedFiles.AssertGoneAsync(factory.Services, deletedFile);
        Assert.True(AssistantReleasedFiles.IsStored(factory.Services, expiredFile));
        using var scope = factory.Services.CreateScope();
        var services = scope.ServiceProvider;
        var candidate = Assert.Single(await services.GetRequiredService<IAssistantRetentionRepository>().ListExpiredAsync(cutoff, null, Ct),
            row => row.Id == expired.Id);
        await PurgeAsync(services, candidate, cutoff);
        var db = services.GetRequiredService<ApplicationDbContext>();
        var conversations = new[] { deleted.Id, expired.Id };
        Assert.False(await db.Set<PlatformAssistantConversation>().AnyAsync(row => conversations.Contains(row.Id), Ct));
        Assert.False(await db.Set<PlatformAssistantMessage>().AnyAsync(row => conversations.Contains(row.ConversationId), Ct));
        Assert.False(await db.Set<PlatformAssistantAttachment>().AnyAsync(row => conversations.Contains(row.ConversationId), Ct));
        await AssistantReleasedFiles.AssertGoneAsync(factory.Services, expiredFile);
    }

    /// <summary>Lo que hace la limpieza del día en un alcance: borra lo vencido y al final pide sacar los archivos.</summary>
    private static async Task PurgeAsync(IServiceProvider services, AssistantConversationRetentionRow candidate, DateTime cutoffUtc)
    {
        var retention = services.GetRequiredService<IAssistantRetentionService>();
        Assert.Equal(1, (await retention.PurgeAsync(candidate, cutoffUtc, Ct)).Value);
        Assert.True((await retention.RequestReleasedFilesAsync(Ct)).IsSuccess);
    }

    private DateTime Now() => factory.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;

    private async Task<string> LinkAsync(Guid tenant, Guid conversationId, DateTime? expiresAtUtc)
    {
        var file = await AssistantReleasedFiles.StoreAsync(factory.Services);
        using var scope = factory.Services.CreateScope();
        var services = scope.ServiceProvider;
        using var entered = services.GetRequiredService<ITenantScope>().Enter(tenant);
        var db = services.GetRequiredService<ApplicationDbContext>();
        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            var message = AssistantMessage.Create(conversationId, "User", "Complete", "Revisá la planilla.", Now());
            var attachment = AssistantAttachment.Create(conversationId, "planilla.pdf", "application/pdf", file, 3, Now());
            attachment.Bind(message.Id);
            db.AddRange(message, attachment);
            if (expiresAtUtc is { } cutoff)
            {
                var row = await db.Set<AssistantConversation>().SingleAsync(row => row.Id == conversationId, ct);
                row.Activity.Touch(cutoff);
                db.Entry(row).Property(row => row.CreatedAtUtc).CurrentValue = cutoff.AddDays(-1);
            }
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        return file;
    }

    private async Task<string> RecordAsync(Guid tenant, AssistantConversation conversation)
    {
        var file = await AssistantReleasedFiles.StoreAsync(factory.Services);
        using var scope = factory.Services.CreateScope();
        var services = scope.ServiceProvider;
        using var entered = services.GetRequiredService<ITenantScope>().Enter(tenant);
        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            services.GetRequiredService<ApplicationDbContext>().AddRange(
                AssistantReleasedFiles.Recording(file, conversation.OwnerUserId, Now(), conversation.Id));
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        return file;
    }

    private async Task<(PlatformAssistantConversation Conversation, string File)> PlatformLinkAsync(Guid owner, DateTime? expiresAtUtc)
    {
        var file = await AssistantReleasedFiles.StoreAsync(factory.Services);
        using var scope = factory.Services.CreateScope();
        var services = scope.ServiceProvider;
        var db = services.GetRequiredService<ApplicationDbContext>();
        var conversation = PlatformAssistantConversation.Create(owner, Now());
        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            var message = PlatformAssistantMessage.Create(conversation.Id, "User", "Complete", "Revisá la planilla.", Now());
            var attachment = PlatformAssistantAttachment.Create(conversation.Id, "planilla.pdf", "application/pdf", file, 3, Now());
            attachment.Bind(message.Id);
            db.AddRange(conversation, message, attachment);
            if (expiresAtUtc is { } cutoff)
            {
                conversation.Activity.Touch(cutoff);
                db.Entry(conversation).Property(row => row.CreatedAtUtc).CurrentValue = cutoff.AddDays(-1);
            }
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        return (conversation, file);
    }
}

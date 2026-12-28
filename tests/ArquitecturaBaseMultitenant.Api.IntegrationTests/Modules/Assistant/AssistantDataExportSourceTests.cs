using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;

/// <summary>El Asistente apagado entrega el historial Personal vigente sin el contexto interno ni el archivo adjunto.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class AssistantDataExportSourceTests(ApiFactory factory)
{
    [Fact]
    public async Task Unknown_reply_provenance_excludes_the_entire_thread_but_known_empty_subjects_and_user_text_are_exported()
    {
        var ct = TestContext.Current.CancellationToken;
        using var client = AssistantTestData.Client(factory);
        var owner = await AccountJourney.RegisterAsync(factory, client, ct);
        var space = await AssistantTestData.ActiveTenantAsync(client);
        var current = await AssistantTestData.ConversationAsync(factory, space, owner.UserId, Access.Consumer);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            using var entered = services.GetRequiredService<ITenantScope>().Enter(space);
            var db = services.GetRequiredService<ApplicationDbContext>();
            await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
            {
                var nowUtc = current.CreatedAtUtc;
                var legacy = AssistantConversation.Create(owner.UserId, Access.Consumer, nowUtc);
                legacy.Update("legacy-title", true, nowUtc);
                db.AddRange(legacy,
                    AssistantMessage.Create(legacy.Id, "User", "Complete", "legacy-question", nowUtc),
                    AssistantMessage.Create(legacy.Id, "Assistant", "Complete", "legacy-reply", nowUtc.AddSeconds(1)));
                var reply = AssistantMessage.Create(current.Id, "Assistant", "Complete", "current-reply", nowUtc.AddSeconds(1));
                reply.SetPrivacySubjects([]);
                db.AddRange(AssistantMessage.Create(current.Id, "User", "Complete", "current-question", nowUtc), reply);
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, ct);
        }

        var export = await AccountDataExportFixture.ReadAsync(factory, owner.UserId, ct);
        Assert.DoesNotContain("legacy-", export.ToString());
        var thread = Assert.Single(export.GetProperty("assistant").EnumerateArray());
        Assert.Collection(thread.GetProperty("messages").EnumerateArray(),
            question => Assert.Equal("current-question", question.GetProperty("text").GetString()),
            answer => Assert.Equal("current-reply", answer.GetProperty("text").GetString()));
    }

    [Fact]
    public async Task Disabled_assistant_exports_personal_conversations_only_with_attachment_names()
    {
        var ct = TestContext.Current.CancellationToken;
        using var client = AssistantTestData.Client(factory);
        using var otherClient = AssistantTestData.Client(factory);
        var owner = await AccountJourney.RegisterAsync(factory, client, ct);
        var other = await AccountJourney.RegisterAsync(factory, otherClient, ct);
        var space = await AssistantTestData.ActiveTenantAsync(client);
        var business = await OrganizationJourney.StageAsync(factory, owner, "Oficina", ct);
        await AssistantTestData.PersonalAsync(factory, false);
        await AssistantTestData.ConversationAsync(factory, business, owner.UserId, Access.Business);
        await AssistantTestData.ConversationAsync(factory, space, other.UserId, Access.Consumer);
        await AssistantTestData.ConversationAsync(factory, space, owner.UserId, Access.Business);
        var conversation = await AssistantTestData.ConversationAsync(factory, space, owner.UserId, Access.Consumer);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            using var entered = services.GetRequiredService<ITenantScope>().Enter(space);
            var db = services.GetRequiredService<ApplicationDbContext>();
            await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
            {
                var nowUtc = conversation.CreatedAtUtc;
                db.Add(AssistantConversation.Create(owner.UserId, Access.Consumer, nowUtc.AddYears(-20)));
                var mixed = AssistantConversation.Create(owner.UserId, Access.Consumer, nowUtc);
                mixed.Update("secret-title", true, nowUtc);
                var reply = AssistantMessage.Create(mixed.Id, "Assistant", "Complete", "secret-foreign", nowUtc);
                reply.SetPrivacySubjects([other.UserId]);
                db.AddRange(mixed, reply);
                var future = AssistantConversation.Create(owner.UserId, Access.Consumer, nowUtc);
                db.AddRange(future, AssistantMessage.Create(future.Id, "FutureRole", "Complete", "secret-future", nowUtc));
                for (var n = 0; n < 110; n++)
                {
                    var message = AssistantMessage.Create(conversation.Id, "User", "Complete", $"mensaje-{n}", nowUtc.AddSeconds(n));
                    message.SetContext("""{"internal":"secret-context"}""");
                    db.Add(message);
                    if (n != 109) continue;
                    var attachment = AssistantAttachment.Create(conversation.Id, "turno.pdf", "application/pdf", "secret-key", 3, nowUtc);
                    attachment.Bind(message.Id);
                    db.Add(attachment);
                }
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, ct);
        }

        var export = await AccountDataExportFixture.ReadAsync(factory, owner.UserId, ct);
        var thread = Assert.Single(export.GetProperty("assistant").EnumerateArray());
        var messages = thread.GetProperty("messages").EnumerateArray().ToArray();
        Assert.Equal(110, messages.Length);
        Assert.Equal("mensaje-0", messages[0].GetProperty("text").GetString());
        Assert.Equal("mensaje-109", messages[^1].GetProperty("text").GetString());
        Assert.Equal("turno.pdf", Assert.Single(messages[^1].GetProperty("attachments").EnumerateArray()).GetString());
        Assert.DoesNotContain("secret-", export.ToString());
    }
}

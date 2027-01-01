using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Tools;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using HelpdeskMcpFixture = ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Integrations.McpTestData;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.ChannelQuestions.Helpdesk;

/// <summary>B15. La misma respuesta para el autor y su integración, sin avisos ni acuses y sin cruzar organizaciones.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class HelpdeskReplyParityTests(ApiFactory factory)
{
    [Fact]
    public async Task Shared_replies_match_across_channels_without_acknowledging_notifying_or_crossing_organizations()
    {
        var ct = AssistantTestData.Ct;
        using var installed = HelpdeskTestHost.Installed(factory);
        using var owner = HelpdeskMcpFixture.Client(installed);
        using var other = HelpdeskMcpFixture.Client(installed);
        var account = await AccountJourney.RegisterAsync(installed, owner, ct);
        var tenant = await HelpdeskRequestPersistenceTests.EnableAsync(installed, owner, account, "Respuestas compartidas");
        var outsider = await AccountJourney.RegisterAsync(installed, other, ct);
        var foreign = await HelpdeskRequestPersistenceTests.EnableAsync(installed, other, outsider, "Otra organización");
        Assert.NotEqual(tenant, foreign);
        await AssistantTestData.EnableAsync(factory, tenant);
        await HelpdeskMcpFixture.EnableAsync(factory, tenant);
        await HelpdeskMcpFixture.EnableAsync(factory, foreign);
        var localToken = await HelpdeskMcpFixture.IssueAsync(owner, Permissions.Helpdesk.ReadAll);
        var foreignToken = await HelpdeskMcpFixture.IssueAsync(other, Permissions.Helpdesk.ReadAll);
        const string tool = "org_helpdesk_request_v1";
        using var client = HelpdeskMcpFixture.Client(installed);
        Assert.Contains(tool, await HelpdeskMcpFixture.ToolsAsync(client, foreignToken));

        await AssistantExecutionActorTests.AcceptNoticeAsync(owner, "/api/organization/assistant/notice");
        var actor = await AssistantExecutionActorTests.CaptureAsync(owner);
        await using var scope = installed.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        services.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenant, TenantKind.Business);
        var request = await HelpdeskReplyReaderTests.SeedAsync(services, account.UserId, HelpdeskVisibility.Shared);
        var db = services.GetRequiredService<ApplicationDbContext>();
        var participant = db.Set<HelpdeskParticipant>().AsNoTracking().Where(p => p.RequestId == request.Id);
        var before = await participant.SingleAsync(ct);
        Assert.True(before.SeenRevision < request.ConversationRevision);
        var input = new { id = request.Id };
        JsonElement assistant;
        await using (var turn = installed.Services.CreateAsyncScope())
        {
            var provider = turn.ServiceProvider;
            var identity = await provider.GetRequiredService<IExecutionActorFactory>().RevalidateAsync(actor, ct);
            Assert.True(identity.IsSuccess);
            using var session = provider.GetRequiredService<IExecutionActorScope>().Enter(identity.Value);
            var catalog = provider.GetRequiredService<AssistantToolCatalog>();
            var toolForOwner = Assert.Single(await catalog.ListAsync(ct), t => t.Key == "my_helpdesk_messages");
            var result = await toolForOwner.ExecuteAsync(JsonSerializer.SerializeToElement(input), ct);
            Assert.True(result.IsSuccess);
            using var projection = JsonDocument.Parse(AssistantProviderJson.Serialize(result.Value));
            assistant = projection.RootElement.GetProperty("data").Clone();
        }

        var shared = (await HelpdeskMcpFixture.ReadAsync(client, localToken, tool, input)).GetProperty("value");
        Assert.Equal(["items", "url"], assistant.EnumerateObject().Select(p => p.Name).Order());
        Assert.Equal(assistant.GetProperty("url").GetString(), shared.GetProperty("url").GetString());
        var replies = shared.GetProperty("items");
        Assert.NotEmpty(replies.EnumerateArray());
        Assert.Equal(Replies(assistant), Replies(shared));

        var denied = await HelpdeskMcpFixture.CallAsync(client, foreignToken, tool, input);
        Assert.True(denied.GetProperty("result").GetProperty("isError").GetBoolean());
        Assert.DoesNotContain("Editada", denied.GetRawText());
        Assert.DoesNotContain(shared.GetProperty("url").GetString()!, denied.GetRawText());
        Assert.Equal(before.SeenRevision, (await participant.SingleAsync(ct)).SeenRevision);
        Assert.False(await db.Set<HelpdeskNoticeDelivery>().AnyAsync(d => d.RequestId == request.Id, ct));

        static (string?, DateTime, DateTime?)[] Replies(JsonElement page) =>
            [.. page.GetProperty("items").EnumerateArray().Select(item => (
                item.GetProperty("text").GetString(), item.GetProperty("createdAtUtc").GetDateTime(),
                item.TryGetProperty("editedAtUtc", out var edited) && edited.ValueKind == JsonValueKind.String
                    ? edited.GetDateTime() : (DateTime?)null))];
    }
}

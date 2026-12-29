using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Integrations;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using Npgsql;
using static ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.AssistantActions.HelpdeskActionScenarios;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;

/// <summary>Prueba descubrimiento y escritura con una credencial de organización contra dos copias sin proveedores.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class HelpdeskMcpTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Only_the_assigned_permission_can_create_and_replay_a_shared_request_without_disclosing_it()
    {
        using var host = HelpdeskTestHost.Installed(factory);
        using var replica = host.WithWebHostBuilder(_ => { });
        using var owner = McpTestData.Client(host);
        var account = await AccountJourney.RegisterAsync(host, owner, Ct);
        var tenant = await HelpdeskRequestPersistenceTests.EnableAsync(host, owner, account, "Soporte para Stock");
        await McpTestData.EnableAsync(factory, tenant);
        AssertOnlyMcp(host.Services);
        using var mcp = McpTestData.Client(host);
        using var other = McpTestData.Client(replica);
        var input = Create(Guid.NewGuid());
        foreach (var permission in new[] { Permissions.Audit.Read, Permissions.Helpdesk.ReadAll })
        {
            var denied = await McpTestData.IssueAsync(owner, permission);
            Assert.DoesNotContain(Tool, await McpTestData.ToolsAsync(mcp, denied));
            Assert.True((await McpTestData.CallAsync(mcp, denied, Tool, input)).TryGetProperty("error", out _));
        }

        var (credentialId, token) = await McpTestData.IssueWithIdAsync(owner, Permissions.Helpdesk.Request);
        var tools = await McpTestData.ToolsAsync(mcp, token);
        Assert.Contains(Tool, tools);
        Assert.DoesNotContain("my_helpdesk_requests_v1", tools);
        Assert.True((await McpTestData.CallAsync(mcp, token, "my_helpdesk_requests_v1", new { })).TryGetProperty("error", out _));
        await McpTestData.RejectedAsync(mcp, token, Tool, new
        {
            type = "Problem",
            title = "Título",
            description = "Falla",
            visibility = "Private",
            idempotencyKey = Guid.NewGuid(),
        }, ValidationError.ErrorCode);

        var receipt = await McpTestData.ReadAsync(mcp, token, Tool, input);
        var id = receipt.GetProperty("id").GetGuid();
        Assert.Equal($"/org/soporte/{id:D}", receipt.GetProperty("path").GetString());
        Assert.False(string.IsNullOrWhiteSpace(receipt.GetProperty("message").GetString()));
        Assert.Equal(["id", "message", "path"], receipt.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        await AssertOneAsync(tenant, credentialId, id);

        using var limits = await owner.GetAsync("/api/organization/helpdesk/limits", Ct);
        var maximum = (await limits.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("requestsPerHour").GetInt32();
        for (var i = 1; i < maximum; i++)
            await McpTestData.ReadAsync(mcp, token, Tool, Create(Guid.NewGuid()));
        await McpTestData.RejectedAsync(other, token, Tool, Create(Guid.NewGuid()), HelpdeskRequestErrors.HourlyLimitReachedCode);
        var replay = await McpTestData.ReadAsync(other, token, Tool, input);
        Assert.True(JsonElement.DeepEquals(receipt, replay));
        var another = await McpTestData.IssueAsync(owner, Permissions.Helpdesk.Request, Permissions.Helpdesk.ReadAll);
        Assert.NotEqual(id, (await McpTestData.ReadAsync(other, another, Tool, input)).GetProperty("id").GetGuid());
        using var absent = McpTestData.Client(factory);
        Assert.DoesNotContain(Tool, await McpTestData.ToolsAsync(absent, token));
        Assert.True((await McpTestData.CallAsync(absent, token, Tool, input)).TryGetProperty("error", out _));
    }

    private async Task AssertOneAsync(Guid tenant, Guid credentialId, Guid id)
    {
        await using var connection = await RuntimeRoleConnection.OpenAsync(factory.RuntimeConnectionString, tenant, Ct);
        await using var query = new NpgsqlCommand("""
            SELECT (SELECT count(*) FROM tenant."HelpdeskRequests") = 1
                AND EXISTS (SELECT 1 FROM tenant."HelpdeskRequests" WHERE "Id" = @id
                    AND "AuthorId" IS NULL AND "AuthorPeriodId" IS NULL AND "CredentialId" = @actor
                    AND "Visibility" = 'Shared' AND "Origin" = 'Mcp')
                AND NOT EXISTS (SELECT 1 FROM tenant."HelpdeskParticipants" WHERE "RequestId" = @id)
                AND (SELECT count(*) FROM tenant."AuditEntries" WHERE "EntityId" = @id
                    AND "ActorKind" = 'Integration' AND "ActorId" = @actor AND "Changes"::jsonb = '{}'::jsonb) = 1
            """, connection);
        query.Parameters.AddWithValue("id", id);
        query.Parameters.AddWithValue("actor", credentialId);
        Assert.True(Assert.IsType<bool>(await query.ExecuteScalarAsync(Ct)));
    }
}

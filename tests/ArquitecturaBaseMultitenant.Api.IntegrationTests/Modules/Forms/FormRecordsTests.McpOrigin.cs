using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Integrations;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

public sealed partial class FormRecordsTests
{
    [Fact]
    public async Task The_Mcp_record_origin_follows_the_live_permission_of_its_own_inbox()
    {
        var world = await SeedAsync("Origen para integración");
        using var owner = world.Client;
        using var mcp = FormsTestData.Client(factory);
        await EnableRecordMcpAsync(world.TenantId);
        await WhatsAppAttentionJourney.EnableAsync(factory, world.TenantId, Ct);
        var (customers, internalChat) = await SendFormsAsync(world, await AddAccountAsync("Remitente de prueba"), StartUtc.AddMinutes(-30));

        const string roleName = "Lectura de registros por integración";
        var recordsAndCustomers = new[] { Permissions.Forms.RecordsRead, Permissions.WhatsApp.Customers };
        using var role = await AccountJourney.PostAsync(owner, "/api/roles",
            new { name = roleName, scope = "Organization", permissions = recordsAndCustomers }, Ct);
        Assert.Equal(HttpStatusCode.Created, role.StatusCode);
        var roleId = await role.Content.ReadFromJsonAsync<Guid>(Ct);
        using var issue = await AccountJourney.PostAsync(owner, "/api/organization/integrations",
            new { name = "Lecturas de prueba", expiresInDays = 90, roles = new[] { new { roleId } } }, Ct);
        Assert.Equal(HttpStatusCode.Created, issue.StatusCode);
        var credential = (await issue.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("secret").GetString()!;

        Assert.Equal<(Guid?, string?)>((customers.ConversationId, "customers"),
            Conversation(await ReadRecordByMcpAsync(mcp, credential, world.FormId, world.Id(5))));
        var hidden = await ReadRecordByMcpAsync(mcp, credential, world.FormId, world.Id(4));
        Assert.Equal<(Guid?, string?)>((null, null), Conversation(hidden));
        Assert.Equal("Remitente de prueba", hidden.GetProperty("sentBy").GetProperty("name").GetString());

        var rolePath = $"/api/roles/{roleId:D}";
        var version = (await owner.GetFromJsonAsync<JsonElement>(rolePath, Ct)).GetProperty("version").GetUInt32();
        using var updated = await owner.PutAsJsonAsync(rolePath,
            new { name = roleName, scope = "Organization", permissions = new[] { Permissions.Forms.RecordsRead, Permissions.WhatsApp.Internal }, version }, Ct);
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        Assert.Equal<(Guid?, string?)>((null, null), Conversation(await ReadRecordByMcpAsync(mcp, credential, world.FormId, world.Id(5))));
        Assert.Equal<(Guid?, string?)>((internalChat.ConversationId, "internal"),
            Conversation(await ReadRecordByMcpAsync(mcp, credential, world.FormId, world.Id(4))));

        var foreign = await SeedAsync("Integración ajena");
        using var foreignOwner = foreign.Client;
        await ReadRecordByMcpAsync(mcp, credential, foreign.FormId, foreign.Id(4), FormDefinitionErrors.NotFound.Code);

        await WhatsAppAttentionJourney.DisableAsync(factory, world.TenantId, Ct);
        var disabled = await ReadRecordByMcpAsync(mcp, credential, world.FormId, world.Id(4));
        Assert.True(IsMissing(disabled, "sentBy"));
        Assert.Equal<(Guid?, string?)>((null, null), Conversation(disabled));
    }

    private async Task EnableRecordMcpAsync(Guid tenantId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            services.GetRequiredService<ITenantFeatureRepository>().Add(
                TenantFeature.Create(tenantId, IntegrationsFeature.Key, true, TenantFeatureSource.Manual, null).Value);
            services.GetRequiredService<ISecurityEventRepository>().Add(SecurityEvent.ForTenantFeatures(AuditActorKind.System,
                Guid.Empty, tenantId, "Habilitación del origen de respuestas por MCP",
                services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime));
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess, saved.IsFailure ? saved.Error.Code : null);
    }

    private static async Task<JsonElement> ReadRecordByMcpAsync(HttpClient client, string secret, Guid formId, Guid recordId,
        string? expectedError = null)
    {
        var reply = await CallFormMcpAsync(client, secret, "tools/call",
            new { name = "org_form_record_v1", arguments = new { formId, recordId } });
        var result = reply.GetProperty("result");
        var failed = result.TryGetProperty("isError", out var error) && error.GetBoolean();
        var payload = result.GetProperty("structuredContent");
        if (expectedError is null)
        {
            Assert.False(failed, payload.GetRawText());
            return payload.GetProperty("value");
        }
        Assert.True(failed);
        Assert.Equal(expectedError, payload.GetProperty("code").GetString());
        return default;
    }

    private static async Task<JsonElement> CallFormMcpAsync(HttpClient client, string secret, string method, object? arguments = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/mcp")
        {
            Content = JsonContent.Create(new { jsonrpc = "2.0", id = 1, method, @params = arguments }),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", secret);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));
        using var response = await client.SendAsync(request, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var message = await response.Content.ReadAsStringAsync(Ct);
        if (response.Content.Headers.ContentType?.MediaType == "text/event-stream")
            message = message.Split('\n', StringSplitOptions.RemoveEmptyEntries)
                .Single(line => line.StartsWith("data:", StringComparison.Ordinal))[5..];

        using var reply = JsonDocument.Parse(message);
        return reply.RootElement.Clone();
    }
}

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Integrations;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Integrations;

/// <summary>Lo que arman las pruebas del servidor MCP: el módulo prendido, una credencial con esos permisos y cada pedido del cliente.</summary>
internal static class McpTestData
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    internal static HttpClient Client(WebApplicationFactory<Program> host) =>
        host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });

    internal static async Task EnableAsync(ApiFactory factory, Guid organization)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            services.GetRequiredService<ITenantFeatureRepository>().Add(
                TenantFeature.Create(organization, IntegrationsFeature.Key, true, TenantFeatureSource.Manual, null).Value);
            services.GetRequiredService<ISecurityEventRepository>().Add(SecurityEvent.ForTenantFeatures(
                AuditActorKind.System, Guid.Empty, organization, "Habilitación en la prueba",
                services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime));
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess, saved.IsFailure ? saved.Error.Code : null);
    }

    /// <summary>El secreto de una credencial nueva con un rol que da exactamente esos permisos.</summary>
    internal static async Task<string> IssueAsync(HttpClient owner, params string[] permissions) =>
        (await IssueWithIdAsync(owner, permissions)).Secret;

    internal static async Task<(Guid Id, string Secret)> IssueWithIdAsync(HttpClient owner, params string[] permissions)
    {
        var name = "Integración " + Guid.NewGuid().ToString("N")[..8];
        using var role = await AccountJourney.PostAsync(owner, "/api/roles",
            new { name, description = (string?)null, scope = "Organization", companyId = (Guid?)null, permissions }, Ct);
        Assert.True(role.StatusCode == HttpStatusCode.Created, await role.Content.ReadAsStringAsync(Ct));
        var roleId = await role.Content.ReadFromJsonAsync<Guid>(Ct);
        using var created = await AccountJourney.PostAsync(owner, "/api/organization/integrations",
            new { name, roles = new[] { new { roleId } }, expiresInDays = 90 }, Ct);
        Assert.True(created.StatusCode == HttpStatusCode.Created, await created.Content.ReadAsStringAsync(Ct));
        var value = await created.Content.ReadFromJsonAsync<JsonElement>(Ct);
        return (value.GetProperty("id").GetGuid(), value.GetProperty("secret").GetString()!);
    }

    internal static async Task<string[]> ToolsAsync(HttpClient client, string token) =>
        [.. (await RpcAsync(client, token, "tools/list", new { })).GetProperty("result").GetProperty("tools").EnumerateArray()
            .Select(tool => tool.GetProperty("name").GetString()!)];

    internal static async Task<string[]> ResourcesAsync(HttpClient client, string token) =>
        [.. (await RpcAsync(client, token, "resources/list", new { })).GetProperty("result").GetProperty("resources").EnumerateArray()
            .Select(resource => resource.GetProperty("uri").GetString()!)];

    /// <summary>Una llamada tal como la contesta el servidor, con <c>error</c> si la herramienta no está disponible.</summary>
    internal static Task<JsonElement> CallAsync(HttpClient client, string token, string tool, object arguments) =>
        RpcAsync(client, token, "tools/call", new { name = tool, arguments });

    /// <summary>Lo que devuelve una llamada que tiene que salir bien; si no, la prueba falla mostrando lo que llegó.</summary>
    internal static async Task<JsonElement> ReadAsync(HttpClient client, string token, string tool, object arguments)
    {
        var response = await CallAsync(client, token, tool, arguments);
        Assert.True(response.TryGetProperty("result", out var result) && !Failed(result), $"{tool}: {response.GetRawText()}");
        return result.GetProperty("structuredContent");
    }

    /// <summary>El error de una llamada que la herramienta rechaza con ese código.</summary>
    internal static async Task<JsonElement> RejectedAsync(HttpClient client, string token, string tool, object arguments, string code)
    {
        var response = await CallAsync(client, token, tool, arguments);
        Assert.True(response.TryGetProperty("result", out var result) && Failed(result), $"{tool}: {response.GetRawText()}");
        var error = result.GetProperty("structuredContent");
        Assert.Equal(code, error.GetProperty("code").GetString());
        return error;
    }

    internal static async Task<JsonElement> RpcAsync(HttpClient client, string token, string method, object @params, string path = "/mcp")
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path)
        {
            Content = JsonContent.Create(new { jsonrpc = "2.0", id = 1, method, @params }),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.Accept.ParseAdd("application/json, text/event-stream");
        using var response = await client.SendAsync(request, Ct);
        var payload = await response.Content.ReadAsStringAsync(Ct);
        Assert.True(response.IsSuccessStatusCode, payload);
        if (response.Content.Headers.ContentType?.MediaType == "text/event-stream")
            payload = payload.Split('\n').First(line => line.StartsWith("data:", StringComparison.Ordinal))[5..];
        using var json = JsonDocument.Parse(payload);
        return json.RootElement.Clone();
    }

    private static bool Failed(JsonElement result) => result.TryGetProperty("isError", out var failed) && failed.GetBoolean();
}

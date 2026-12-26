using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Organization;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Integrations;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Idempotency;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Integrations;

/// <summary>
/// Un sistema externo que llama a una organización en mantenimiento o con sus datos sin responder (E10-H, K1) recibe el motivo en el
/// resultado de la herramienta, sin que se ejecute nada. Primero se autoriza, y lo demás del servidor sigue igual.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class McpPausedOrganizationTests(ApiFactory factory)
{
    private const string Integrations = "/api/organization/integrations";
    private readonly SimulatedTenantAvailability _availability = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(TenantAvailabilityState.Maintenance, TenantErrors.MaintenanceCode,
        "La organización está en mantenimiento.", "The organization is under maintenance.")]
    [InlineData(TenantAvailabilityState.DataUnavailable, TenantErrors.DataUnavailableCode,
        "No pudimos acceder a los datos de la organización.", "We couldn't reach the organization's data.")]
    public async Task Every_call_says_why_without_running_anything_and_the_same_key_runs_once_when_it_is_back(
        TenantAvailabilityState state, string code, string spanish, string english)
    {
        await using var host = Host();
        using var owner = CreateClient(factory);
        var (organization, credential, secret) = await IntegrateAsync(owner, "Pausa por MCP");
        using var mcp = CreateClient(host);
        _availability.Set(organization, state);

        var key = Guid.CreateVersion7();
        var create = new { name = "Lectura externa", scope = "Organization", permissions = new[] { Permissions.Users.Read }, idempotencyKey = key };
        (string Tool, object Arguments)[] calls =
        [
            ("org_users_v1", new { page = 1, pageSize = 10 }),
            ("members_v1", new { metrics = new[] { new { key = "count" } } }),
            ("roles_create_v1", create),
            ("submit_feedback_v1", new { kind = "missing", detail = "Falta una herramienta" }),
            ("org_help_v1", new { search = "inicio" }),
            // El motivo llega antes de leer los argumentos.
            ("org_users_v1", new { page = "uno" }),
        ];
        foreach (var (tool, arguments) in calls)
        {
            foreach (var (language, reason) in new[] { ("es", spanish), ("en", english) })
            {
                var result = (await CallAsync(mcp, secret, "tools/call", new { name = tool, arguments }, language)).GetProperty("result");
                Assert.True(result.GetProperty("isError").GetBoolean(), tool);
                var body = result.GetProperty("structuredContent");
                Assert.Equal(["code", "detail", "traceId"], body.EnumerateObject().Select(property => property.Name));
                Assert.Equal(code, body.GetProperty("code").GetString());
                Assert.StartsWith(reason, body.GetProperty("detail").GetString(), StringComparison.Ordinal);
                Assert.NotEmpty(body.GetProperty("traceId").GetString()!);
                Assert.Equal(body.GetRawText(), Assert.Single(result.GetProperty("content").EnumerateArray()).GetProperty("text").GetString());
            }
        }

        // Una guía como recurso no tiene otro resultado que su texto: el motivo va como error, y a la que no existe le sigue diciendo que no está.
        foreach (var (language, reason) in new[] { ("es", spanish), ("en", english) })
        {
            var error = (await CallAsync(mcp, secret, "resources/read", new { uri = "help://business.home" }, language)).GetProperty("error");
            Assert.StartsWith(reason, error.GetProperty("message").GetString(), StringComparison.Ordinal);
            Assert.Equal(code, error.GetProperty("data").GetProperty("code").GetString());
        }

        var unknown = (await CallAsync(mcp, secret, "resources/read", new { uri = "help://no.existe" })).GetProperty("error");
        Assert.Equal("Integrations.Resource.NotFound", unknown.GetProperty("data").GetProperty("code").GetString());

        // Nada se guardó, y la clave sigue sin usar.
        Assert.Empty(await RolesAsync(owner, create.name));
        Assert.Equal(0, (await owner.GetFromJsonAsync<JsonElement>($"{Integrations}/{credential:D}/feedback", Ct)).GetProperty("items").GetArrayLength());
        Assert.False(await IsReservedAsync(key));

        // Una credencial no tiene sesión que volver a abrir: apenas vuelve la organización, la misma clave ejecuta, una sola vez.
        _availability.Reopen(organization);
        var ids = new List<Guid>();
        for (var attempt = 0; attempt < 2; attempt++)
        {
            var result = (await CallAsync(mcp, secret, "tools/call", new { name = "roles_create_v1", arguments = create })).GetProperty("result");
            Assert.False(result.TryGetProperty("isError", out var failed) && failed.GetBoolean(), result.GetRawText());
            ids.Add(result.GetProperty("structuredContent").GetProperty("id").GetGuid());
        }

        Assert.Equal(ids[0], ids[1]);
        Assert.Equal([ids[0]], await RolesAsync(owner, create.name));
    }

    [Fact]
    public async Task A_bad_credential_a_tool_it_does_not_have_the_listing_and_another_organization_answer_as_always()
    {
        await using var host = Host();
        using var owner = CreateClient(factory);
        using var otherOwner = CreateClient(factory);
        var (organization, _, secret) = await IntegrateAsync(owner, "Pausa por MCP");
        var (_, _, otherSecret) = await IntegrateAsync(otherOwner, "Vecina por MCP");
        using var mcp = CreateClient(host);
        _availability.Set(organization, TenantAvailabilityState.Maintenance);

        using (var refused = await SendAsync(mcp, secret[..^1] + (secret[^1] == 'A' ? 'B' : 'A'), "tools/call",
            new { name = "org_users_v1", arguments = new { page = 1, pageSize = 10 } }))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, refused.StatusCode);
            Assert.Equal(IntegrationCredentialErrors.InvalidCode,
                (await refused.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString());
        }

        // Quien no tiene la herramienta no se entera de la pausa, y una inventada responde lo mismo.
        foreach (var tool in new[] { "org_audit_v1", "no_existe_v1" })
        {
            var reply = await CallAsync(mcp, secret, "tools/call", new { name = tool, arguments = new { } });
            Assert.False(reply.TryGetProperty("result", out _));
            Assert.Equal("La herramienta no está disponible.", reply.GetProperty("error").GetProperty("message").GetString());
        }

        var opened = await CallAsync(mcp, secret, "initialize", new
        {
            protocolVersion = "2025-11-25",
            capabilities = new { },
            clientInfo = new { name = "pausa-test", version = "1.0.0" },
        });
        Assert.True(opened.TryGetProperty("result", out _), opened.GetRawText());
        var tools = (await CallAsync(mcp, secret, "tools/list")).GetProperty("result").GetProperty("tools").EnumerateArray()
            .Select(tool => tool.GetProperty("name").GetString()).ToArray();
        Assert.Contains("org_users_v1", tools);
        Assert.Contains("roles_create_v1", tools);
        Assert.Contains("help://business.home", (await CallAsync(mcp, secret, "resources/list")).GetProperty("result").GetProperty("resources")
            .EnumerateArray().Select(resource => resource.GetProperty("uri").GetString()));

        var neighbor = (await CallAsync(mcp, otherSecret, "tools/call",
            new { name = "org_users_v1", arguments = new { page = 1, pageSize = 10 } })).GetProperty("result");
        Assert.Equal(1, neighbor.GetProperty("structuredContent").GetProperty("value").GetProperty("totalCount").GetInt32());
    }

    private WebApplicationFactory<Program> Host() => factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        services.Replace(ServiceDescriptor.Singleton<ITenantAvailability>(_availability))));

    private static HttpClient CreateClient(WebApplicationFactory<Program> host) =>
        host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });

    /// <summary>Una organización con una credencial que lee personas y administra roles. La web de su Dueño no pasa por el estado simulado.</summary>
    private async Task<(Guid Organization, Guid Credential, string Secret)> IntegrateAsync(HttpClient owner, string name)
    {
        var organization = await OrganizationJourney.StageAsync(factory, await AccountJourney.RegisterAsync(factory, owner, Ct), name, Ct);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            Assert.True((await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
            {
                services.GetRequiredService<ITenantFeatureRepository>().Add(
                    TenantFeature.Create(organization, IntegrationsFeature.Key, true, TenantFeatureSource.Manual, null).Value);
                services.GetRequiredService<ISecurityEventRepository>().Add(SecurityEvent.ForTenantFeatures(AuditActorKind.System, Guid.Empty,
                    organization, "Habilitación en la prueba", services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime));
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, Ct)).IsSuccess);
        }

        await AccountJourney.AuthorizeAsync(owner, "business", Ct, organization);
        using var role = await AccountJourney.PostAsync(owner, "/api/roles",
            new { name = "Sistema externo", scope = "Organization", permissions = new[] { Permissions.Roles.Manage, Permissions.Users.Read } }, Ct);
        Assert.Equal(HttpStatusCode.Created, role.StatusCode);
        var roleId = await role.Content.ReadFromJsonAsync<Guid>(Ct);
        using var issued = await AccountJourney.PostAsync(owner, Integrations, new { name = "ERP", expiresInDays = 90, roles = new[] { new { roleId } } }, Ct);
        Assert.Equal(HttpStatusCode.Created, issued.StatusCode);
        var credential = await issued.Content.ReadFromJsonAsync<JsonElement>(Ct);
        return (organization, credential.GetProperty("id").GetGuid(), credential.GetProperty("secret").GetString()!);
    }

    private static async Task<Guid[]> RolesAsync(HttpClient owner, string name) =>
        [.. (await owner.GetFromJsonAsync<JsonElement>("/api/roles/paged?search=" + Uri.EscapeDataString(name), Ct)).GetProperty("items")
            .EnumerateArray().Select(role => role.GetProperty("id").GetGuid())];

    private async Task<bool> IsReservedAsync(Guid key)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<IdempotencyKey>().AnyAsync(row => row.Key == key, Ct);
    }

    private static async Task<JsonElement> CallAsync(HttpClient client, string secret, string method, object? parameters = null, string language = "es")
    {
        using var response = await SendAsync(client, secret, method, parameters, language);
        var message = await response.Content.ReadAsStringAsync(Ct);
        Assert.True(response.StatusCode == HttpStatusCode.OK, message);
        if (response.Content.Headers.ContentType?.MediaType == "text/event-stream")
            message = message.Split('\n').First(line => line.StartsWith("data:", StringComparison.Ordinal))[5..];
        using var reply = JsonDocument.Parse(message);
        return reply.RootElement.Clone();
    }

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, string secret, string method, object? parameters, string language = "es")
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/mcp")
        {
            Content = JsonContent.Create(new { jsonrpc = "2.0", id = 1, method, @params = parameters }),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", secret);
        request.Headers.Accept.ParseAdd("application/json, text/event-stream");
        request.Headers.AcceptLanguage.ParseAdd(language);
        return await client.SendAsync(request, Ct);
    }
}

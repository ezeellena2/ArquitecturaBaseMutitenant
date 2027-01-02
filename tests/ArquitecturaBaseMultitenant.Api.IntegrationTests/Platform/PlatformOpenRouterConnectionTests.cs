using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Settings;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Platform;

/// <summary>La conexión se administra sin Soporte ni Asistente. Solo se simula la red hacia OpenRouter.</summary>
public sealed class PlatformOpenRouterConnectionTests
{
    private const string Path = "/api/platform/settings/integrations/openrouter";
    private const string First = "ficticia-inicial-de-prueba";
    private const string Next = "ficticia-renovada-de-prueba";
    private const string Invalid = "ficticia-rechazada-de-prueba";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Only_an_operator_who_manages_settings_can_read_test_or_save()
    {
        await using var database = new ApiFactory();
        await database.InitializeAsync();
        var account = new Account();
        await using var host = account.Start(database);
        using var anonymous = Client(host);
        await DeniedAsync(anonymous, HttpStatusCode.Unauthorized);
        using var reader = Client(host);
        await OperatorAsync(host, reader, PlatformPermissions.Settings.Read);
        await DeniedAsync(reader, HttpStatusCode.Forbidden);
        Assert.Empty(account.Calls);

        static async Task DeniedAsync(HttpClient client, HttpStatusCode expected)
        {
            using var read = await client.GetAsync(Path, Ct);
            using var test = await PlatformJourney.PostAsync(client, Path + "/test", new { version = 0, apiKey = First }, Ct);
            using var save = await client.PutAsJsonAsync(Path, Save(0, Guid.NewGuid()), Ct);
            Assert.Equal([expected, expected, expected], [read.StatusCode, test.StatusCode, save.StatusCode]);
        }
    }

    [Fact]
    public async Task Testing_and_saving_require_the_second_factor_again_when_the_proof_expired()
    {
        await using var database = new ApiFactory();
        await database.InitializeAsync();
        var account = new Account();
        await using var host = account.Start(database);
        using var manager = Client(host);
        var user = await OperatorAsync(host, manager, PlatformPermissions.Settings.Manage);
        await ExpireAsync(host.Services, user);
        using (var denied = await PlatformJourney.PostAsync(manager, Path + "/test", new { version = 0, apiKey = First }, Ct))
            await AssertProofRequiredAsync(denied);
        Assert.Empty(account.Calls);
        await ConfirmAsync(host.Services, manager, user);
        var id = (await TestAsync(manager, new { version = 0, apiKey = First })).GetProperty("testId").GetGuid();
        await ExpireAsync(host.Services, user);
        using (var denied = await manager.PutAsJsonAsync(Path, Save(0, id), Ct))
            await AssertProofRequiredAsync(denied);
        using var read = await manager.GetAsync(Path, Ct);
        Assert.False((await ReadAsync(read)).GetProperty("configured").GetBoolean());
    }

    [Fact]
    public async Task A_rotation_keeps_the_key_private_and_the_previous_one_until_saved()
    {
        await using var database = new ApiFactory();
        await database.InitializeAsync();
        var account = new Account();
        await using var host = account.Start(database);
        using var manager = Client(host);
        await OperatorAsync(host, manager, PlatformPermissions.Settings.Manage);
        var proof = (await TestAsync(manager, new { version = 0, apiKey = First })).GetProperty("testId").GetGuid();

        // Otro operador autorizado no puede usar el comprobante.
        using var other = Client(host);
        await OperatorAsync(host, other, PlatformPermissions.Settings.Manage);
        using (var stolen = await other.PutAsJsonAsync(Path, Save(0, proof), Ct))
            Assert.Equal(HttpStatusCode.Conflict, stolen.StatusCode);

        var version = await SaveAsync(manager, 0, proof);
        var rejected = await TestAsync(manager, new { version, apiKey = Invalid });
        Assert.False(rejected.GetProperty("success").GetBoolean());
        Assert.Equal(version, rejected.GetProperty("version").GetUInt32());
        var current = await TestAsync(manager, new { version });
        Assert.True(current.GetProperty("success").GetBoolean());
        Assert.Equal([First, Invalid, First], account.Calls);
        version = current.GetProperty("version").GetUInt32();

        var renewed = (await TestAsync(manager, new { version, apiKey = Next })).GetProperty("testId").GetGuid();
        using (var leaked = await manager.PutAsJsonAsync(Path, new { version, testId = renewed, reason = "Cambio a " + Next }, Ct))
            Assert.Equal(HttpStatusCode.BadRequest, leaked.StatusCode);
        version = await SaveAsync(manager, version, renewed);
        Assert.True((await TestAsync(manager, new { version })).GetProperty("success").GetBoolean());
        Assert.Equal(Next, account.Calls[^1]);

        await using var scope = host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var stored = await db.Set<PlatformOpenRouterCredential>().AsNoTracking().SingleAsync(Ct);
        var events = await db.Set<SecurityEvent>().AsNoTracking()
            .Where(item => item.Type == SecurityEventType.PlatformSettingsChanged).ToListAsync(Ct);
        Assert.Equal(2, events.Count(item => item.Reason == "Conexión de prueba"));
        var evidence = stored.ProtectedKey + JsonSerializer.Serialize(events);
        foreach (var key in new[] { First, Next, Invalid }) Assert.DoesNotContain(key, evidence, StringComparison.Ordinal);
    }

    private static object Save(uint version, Guid testId) => new { version, testId, reason = "Conexión de prueba" };

    private static HttpClient Client(WebApplicationFactory<Program> host) =>
        host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });

    private static async Task<Guid> OperatorAsync(WebApplicationFactory<Program> host, HttpClient client, string permission)
    {
        var account = await AccountJourney.RegisterAsync(host, client, Ct);
        await PlatformOperators.GrantAsync(host.Services, account.UserId, [permission], Ct);
        await AccountJourney.AuthorizeAsync(client, "platform", Ct);
        return account.UserId;
    }

    private static async Task ExpireAsync(IServiceProvider services, Guid user)
    {
        await using var scope = services.CreateAsyncScope();
        var past = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime.AddMinutes(-1);
        Assert.Equal(1, await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().PlatformSessions
            .Where(row => row.UserId == user).ExecuteUpdateAsync(row => row.SetProperty(item => item.RecentProofUntilUtc, past), Ct));
    }

    private static async Task ConfirmAsync(IServiceProvider services, HttpClient client, Guid user)
    {
        var code = await PlatformFactorJourney.CurrentCodeAsync(services, user, Ct);
        using var result = await PlatformJourney.PostAsync(client, "/api/platform/reauthentication", new { method = "authenticator", code }, Ct);
        Assert.Equal(HttpStatusCode.OK, result.StatusCode);
    }

    private static async Task AssertProofRequiredAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal(PlatformReauthenticationErrors.RequiredCode, problem.GetProperty("code").GetString());
    }

    private static async Task<JsonElement> TestAsync(HttpClient client, object body)
    {
        using var response = await PlatformJourney.PostAsync(client, Path + "/test", body, Ct);
        return await ReadAsync(response);
    }

    private static async Task<uint> SaveAsync(HttpClient client, uint version, Guid testId)
    {
        using var response = await client.PutAsJsonAsync(Path, Save(version, testId), Ct);
        var state = await ReadAsync(response);
        Assert.True(state.GetProperty("configured").GetBoolean());
        Assert.NotEqual(version, state.GetProperty("version").GetUInt32());
        return state.GetProperty("version").GetUInt32();
    }

    private static async Task<JsonElement> ReadAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync(Ct);
        foreach (var key in new[] { First, Next, Invalid }) Assert.DoesNotContain(key, body, StringComparison.Ordinal);
        using var document = JsonDocument.Parse(body);
        return document.RootElement.Clone();
    }

    private sealed class Account
    {
        public List<string> Calls { get; } = [];

        public WebApplicationFactory<Program> Start(ApiFactory database) => database.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.ConfigureAll<HttpClientFactoryOptions>(options =>
                options.HttpMessageHandlerBuilderActions.Add(handler => handler.PrimaryHandler = new Wire(this)))));
    }

    private sealed class Wire(Account account) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.Equal("https://openrouter.ai/api/v1/key", request.RequestUri!.AbsoluteUri);
            var key = request.Headers.Authorization!.Parameter!;
            account.Calls.Add(key);
            return Task.FromResult(key == Invalid ? new HttpResponseMessage(HttpStatusCode.Unauthorized)
                : new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = JsonContent.Create(new { data = new { is_management_key = false, expires_at = (string?)null } }),
                });
        }
    }
}

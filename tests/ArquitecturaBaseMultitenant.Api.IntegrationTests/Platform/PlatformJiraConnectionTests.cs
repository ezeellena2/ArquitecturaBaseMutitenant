using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Platform;

/// <summary>La conexión de Plataforma se administra sin configurar Soporte. Solo se simula el transporte a Jira.</summary>
[Collection(ApiTestGroup.Name)]
public sealed partial class PlatformJiraConnectionTests
{
    private const string Path = "/api/platform/settings/integrations/jira";
    private const string Site = "https://equipo-ficticio.atlassian.net";
    private const string Email = "servicio@example.test";
    private const string First = "ficticia-inicial-de-prueba";
    private const string Next = "ficticia-renovada-de-prueba";
    private const string Invalid = "ficticia-rechazada-de-prueba";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static object Initial => new { version = 0, site = Site, email = Email, apiKey = First };
    private static object Save(uint version, Guid testId) => new { version, testId, reason = "Conexión de prueba" };

    [Fact]
    public async Task Anonymous_and_read_only_operators_cannot_manage_the_connection_or_contact_Jira()
    {
        await using var database = new ApiFactory();
        await database.InitializeAsync();
        var jira = new Jira();
        await using var host = jira.Start(database);
        using var anonymous = Client(host);
        await DeniedAsync(anonymous, HttpStatusCode.Unauthorized);
        using var reader = Client(host);
        await OperatorAsync(host, reader, manage: false);
        await DeniedAsync(reader, HttpStatusCode.Forbidden);
        Assert.Empty(jira.Calls);

        static async Task DeniedAsync(HttpClient client, HttpStatusCode expected)
        {
            using var read = await client.GetAsync(Path, Ct);
            using var test = await PlatformJourney.PostAsync(client, Path + "/test", Initial, Ct);
            using var save = await client.PutAsJsonAsync(Path, Save(0, Guid.NewGuid()), Ct);
            Assert.Equal(expected, read.StatusCode);
            Assert.Equal(expected, test.StatusCode);
            Assert.Equal(expected, save.StatusCode);
        }
    }

    [Fact]
    public async Task Testing_and_saving_each_require_recent_proof_and_retrying_the_same_probe_calls_Jira_once()
    {
        await using var database = new ApiFactory();
        await database.InitializeAsync();
        var jira = new Jira();
        await using var host = jira.Start(database);
        using var manager = Client(host);
        var user = await OperatorAsync(host, manager);
        var key = Guid.NewGuid();
        await ExpireAsync(host.Services, user);
        await AssertUnconfiguredAsync(manager);
        using (var denied = await ProbeAsync()) await AssertProofRequiredAsync(denied);
        Assert.Empty(jira.Calls);
        await ConfirmAsync(host.Services, manager, user);

        using var tested = await ProbeAsync();
        var id = SuccessfulTest(await ReadAsync(tested));
        using var replay = await ProbeAsync();
        Assert.Equal(id, SuccessfulTest(await ReadAsync(replay)));
        Assert.Equal(First, Assert.Single(jira.Calls));
        await ExpireAsync(host.Services, user);
        using (var denied = await manager.PutAsJsonAsync(Path, Save(0, id), Ct))
            await AssertProofRequiredAsync(denied);
        await AssertUnconfiguredAsync(manager);
        await ConfirmAsync(host.Services, manager, user);
        await SaveAsync(manager, 0, id);
        Assert.Single(jira.Calls);

        Task<HttpResponseMessage> ProbeAsync() =>
            PlatformFactorJourney.PostAsync(host.Services, manager, Path + "/test", Initial, Ct, key);
    }

    [Fact]
    public async Task A_service_account_key_with_another_email_is_explained_without_contacting_Jira()
    {
        const string key = "ATSTT-ficticia-de-prueba";
        await using var database = new ApiFactory();
        await database.InitializeAsync();
        var jira = new Jira();
        await using var host = jira.Start(database);
        using var manager = Client(host);
        await OperatorAsync(host, manager);
        await ExplainedAsync(new { version = 0, site = Site, email = Email, apiKey = key });
        Assert.Empty(jira.Calls);

        // Al renovar, la cuenta guardada tampoco admite esa clave.
        var version = await SaveAsync(manager, 0, SuccessfulTest(await TestAsync(manager, Initial)));
        await ExplainedAsync(new { version, apiKey = key });
        Assert.Equal(First, Assert.Single(jira.Calls));
        Assert.Equal(version, await CurrentVersionAsync(manager));

        async Task ExplainedAsync(object candidate)
        {
            using var response = await PlatformJourney.PostAsync(manager, Path + "/test", candidate, Ct);
            var body = await response.Content.ReadAsStringAsync(Ct);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            using var problem = JsonDocument.Parse(body);
            Assert.Equal("Settings.Jira.ServiceAccountEmailRequired", problem.RootElement.GetProperty("code").GetString());
            var message = Assert.Single(problem.RootElement.GetProperty("errors").GetProperty("email").EnumerateArray()).GetString();
            Assert.Contains("@serviceaccount.atlassian.com", message, StringComparison.Ordinal);
            Assert.DoesNotContain("ATSTT", body, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task A_successful_probe_does_not_grant_another_authorized_operator_the_right_to_save_it()
    {
        await using var database = new ApiFactory();
        await database.InitializeAsync();
        var jira = new Jira();
        await using var host = jira.Start(database);
        using var first = Client(host);
        using var second = Client(host);
        await OperatorAsync(host, first);
        await OperatorAsync(host, second);
        var id = SuccessfulTest(await TestAsync(first, Initial));
        await AssertUnconfiguredAsync(second);
        using var rejected = await second.PutAsJsonAsync(Path, Save(0, id), Ct);
        Assert.Equal(HttpStatusCode.Conflict, rejected.StatusCode);
        await AssertUnconfiguredAsync(first);
        Assert.Equal(First, Assert.Single(jira.Calls));
    }

    [Fact]
    public async Task A_new_operator_can_use_the_saved_rotation_after_restart_without_the_original_session()
    {
        await using var database = new ApiFactory();
        await database.InitializeAsync();
        var jira = new Jira();
        uint version;
        await using (var host = jira.Start(database))
        {
            using var manager = Client(host);
            await OperatorAsync(host, manager);
            await AssertUnconfiguredAsync(manager);
            var initial = await TestAsync(manager, Initial);
            Assert.Equal(0u, initial.GetProperty("version").GetUInt32());
            version = await SaveAsync(manager, 0, SuccessfulTest(initial));
            Assert.Equal(version, await CurrentVersionAsync(manager));
            var failed = await TestAsync(manager, new { version, apiKey = Invalid });
            Assert.False(failed.GetProperty("success").GetBoolean());
            Assert.Equal(version, failed.GetProperty("version").GetUInt32());
            Assert.True(!failed.TryGetProperty("testId", out var proof) || proof.ValueKind == JsonValueKind.Null);

            var check = await TestAsync(manager, new { version });
            Assert.True(check.GetProperty("success").GetBoolean());
            Assert.Equal(new[] { First, Invalid, First }, jira.Calls);
            Assert.NotEqual(version, check.GetProperty("version").GetUInt32());
            version = check.GetProperty("version").GetUInt32();
            Assert.Equal(version, await CurrentVersionAsync(manager));
            var candidate = await TestAsync(manager, new { version, apiKey = Next });
            Assert.Equal(version, candidate.GetProperty("version").GetUInt32());
            Assert.Equal(version, await CurrentVersionAsync(manager));
            version = await SaveAsync(manager, version, SuccessfulTest(candidate));
        }

        // Se conserva la base aislada y el anillo de prueba. El nuevo servidor usa otra cuenta y otro cliente.
        await using var restarted = jira.Start(database);
        using var other = Client(restarted);
        await OperatorAsync(restarted, other);
        using var read = await other.GetAsync(Path, Ct);
        var state = await ReadAsync(read);
        Assert.True(state.GetProperty("configured").GetBoolean());
        Assert.Equal(version, state.GetProperty("version").GetUInt32());
        Assert.Equal(Site, state.GetProperty("site").GetString());
        Assert.Equal(Email, state.GetProperty("email").GetString());
        var current = await TestAsync(other, new { version });
        Assert.True(current.GetProperty("success").GetBoolean());
        Assert.Equal(new[] { First, Invalid, First, Next, Next }, jira.Calls);
    }

    [Fact]
    public async Task A_pending_request_uses_the_rotated_connection_once_after_restart_without_an_operator_session()
    {
        await using var database = new ApiFactory();
        await database.InitializeAsync();
        var jira = new Jira();
        Guid tenant;
        Guid request;
        await using (var host = jira.Start(database, install: true))
        {
            using var client = Client(host);
            var owner = await AccountJourney.RegisterAsync(host, client, Ct);
            tenant = await HelpdeskRequestPersistenceTests.EnableAsync(host, client, owner, "Pedidos en espera");
            using var accepted = await HelpdeskRequestPersistenceTests.SubmitAsync(client, Guid.NewGuid().ToString("N"), "Falla simulada");
            Assert.Equal(HttpStatusCode.Accepted, accepted.StatusCode);
            request = (await accepted.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetGuid();
            Assert.Equal(HelpdeskDeliveryState.Pending, await ProcessAsync(host.Services, tenant, request));
            Assert.Empty(jira.Calls);

            using var manager = Client(host);
            await OperatorAsync(host, manager);
            var version = await SaveAsync(manager, 0, SuccessfulTest(await TestAsync(manager, Initial)));
            var probe = await TestAsync(manager, new { version, apiKey = Next });
            await SaveAsync(manager, version, SuccessfulTest(probe));
        }

        await using var restarted = jira.Start(database, install: true);
        Assert.Equal(HelpdeskDeliveryState.Delivered, await ProcessAsync(restarted.Services, tenant, request));
        Assert.Equal(HelpdeskDeliveryState.Delivered, await ProcessAsync(restarted.Services, tenant, request));
        Assert.Equal(new[] { First, Next, "pedido" }, jira.Calls.Take(3));
        Assert.Contains("lectura", jira.Calls);
        Assert.All(jira.Calls.Skip(3), call => Assert.Equal("lectura", call));
    }

    private static async Task<HelpdeskDeliveryState> ProcessAsync(IServiceProvider provider, Guid tenant, Guid id)
    {
        await using var scope = provider.CreateAsyncScope();
        var services = scope.ServiceProvider;
        services.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenant, TenantKind.Business);
        var reader = services.GetRequiredService<IHelpdeskInboxRepository>();
        foreach (var step in services.GetServices<IHelpdeskSyncStep>())
            Assert.True((await step.ExecuteAsync(id, Ct)).IsSuccess);
        return (await reader.ReadRequestAsync(id, Ct))!.DeliveryState;
    }

    private static HttpClient Client(WebApplicationFactory<Program> host) =>
        host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });

    private static async Task<Guid> OperatorAsync(WebApplicationFactory<Program> host, HttpClient client, bool manage = true)
    {
        var account = await AccountJourney.RegisterAsync(host, client, Ct);
        await PlatformOperators.GrantAsync(host.Services, account.UserId,
            manage ? [PlatformPermissions.Settings.Manage] : [PlatformPermissions.Settings.Read], Ct);
        await AccountJourney.AuthorizeAsync(client, "platform", Ct);
        return account.UserId;
    }

    private static async Task ExpireAsync(IServiceProvider services, Guid user)
    {
        await using var scope = services.CreateAsyncScope();
        var past = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime.AddMinutes(-1);
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Equal(1, await db.PlatformSessions.Where(row => row.UserId == user)
            .ExecuteUpdateAsync(setters => setters.SetProperty(row => row.RecentProofUntilUtc, past), Ct));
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

    private static async Task<uint> CurrentVersionAsync(HttpClient client)
    {
        using var response = await client.GetAsync(Path, Ct);
        var state = await ReadAsync(response);
        Assert.True(state.GetProperty("configured").GetBoolean());
        return state.GetProperty("version").GetUInt32();
    }

    private static async Task AssertUnconfiguredAsync(HttpClient client)
    {
        using var response = await client.GetAsync(Path, Ct);
        var state = await ReadAsync(response);
        Assert.False(state.GetProperty("configured").GetBoolean());
        Assert.Equal(0u, state.GetProperty("version").GetUInt32());
    }

    private static async Task<JsonElement> TestAsync(HttpClient client, object body)
    {
        using var response = await PlatformJourney.PostAsync(client, Path + "/test", body, Ct);
        return await ReadAsync(response);
    }

    private static Guid SuccessfulTest(JsonElement result)
    {
        Assert.True(result.GetProperty("success").GetBoolean());
        var id = result.GetProperty("testId").GetGuid();
        Assert.NotEqual(Guid.Empty, id);
        return id;
    }

    private static async Task<uint> SaveAsync(HttpClient client, uint version, Guid id)
    {
        using var response = await client.PutAsJsonAsync(Path, Save(version, id), Ct);
        var state = await ReadAsync(response);
        Assert.True(state.GetProperty("configured").GetBoolean());
        var updated = state.GetProperty("version").GetUInt32();
        Assert.NotEqual(version, updated);
        return updated;
    }

    private static async Task<JsonElement> ReadAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync(Ct);
        foreach (var token in new[] { First, Next, Invalid }) Assert.DoesNotContain(token, body);
        using var document = JsonDocument.Parse(body);
        var data = document.RootElement;
        Assert.False(data.TryGetProperty("apiKey", out _));
        Assert.False(data.TryGetProperty("projectKey", out _));
        Assert.False(data.TryGetProperty("projectName", out _));
        return data.Clone();
    }

    private sealed class Jira
    {
        private readonly IDataProtectionProvider ring = new EphemeralDataProtectionProvider();
        public List<string> Calls { get; } = [];
        public List<string> PermissionChecks { get; } = [];
        public bool CanComment { get; init; } = true;

        public WebApplicationFactory<Program> Start(ApiFactory database, bool install = false) => database.WithWebHostBuilder(builder =>
        {
            if (install)
            {
                HelpdeskTestHost.Configure(builder, syncWorker: false);
                builder.UseSetting("Authentication:Issuer", "https://localhost");
                builder.UseSetting("Helpdesk:Jira:AccountEmail", string.Empty);
                builder.UseSetting("Helpdesk:Jira:ApiToken", string.Empty);
            }
            builder.UseSetting("Helpdesk:Jira:BaseUrl", string.Empty);
            builder.UseSetting("Helpdesk:SyncWorkerEnabled", "false");
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton(ring);
                services.ConfigureAll<HttpClientFactoryOptions>(options => options.HttpMessageHandlerBuilderActions.Add(
                    handler => handler.PrimaryHandler = new Transport(handler.Name, this)));
            });
        });
    }

    private sealed class Transport(string? name, Jira jira) : HttpMessageHandler
    {
        private readonly List<string> calls = jira.Calls;

        private async Task<HttpResponseMessage> CreateAsync(HttpRequestMessage request, CancellationToken ct)
        {
            calls.Add("pedido");
            Assert.Equal(Convert.ToBase64String(Encoding.UTF8.GetBytes($"{Email}:{Next}")), request.Headers.Authorization!.Parameter);
            var payload = await request.Content!.ReadFromJsonAsync<JsonElement>(ct);
            Assert.False(payload.GetProperty("fields").TryGetProperty("reporter", out _));
            return new HttpResponseMessage(HttpStatusCode.Created)
            {
                Content = JsonContent.Create(new { id = "104", key = "SOP-104", self = Site + "/rest/api/3/issue/104" }),
            };
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.Method == HttpMethod.Post && request.RequestUri?.AbsoluteUri == Site + "/rest/api/3/issue")
                return CreateAsync(request, cancellationToken);
            if (request.Method == HttpMethod.Get && request.RequestUri!.GetLeftPart(UriPartial.Path) == Site + "/rest/api/3/issue/104")
            {
                calls.Add("lectura");
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
            }
            if (request.RequestUri!.AbsolutePath == "/rest/api/3/mypermissions")
            {
                Assert.Equal("PlatformJira", name);
                Assert.Equal(HttpMethod.Get, request.Method);
                Assert.Equal("Basic", request.Headers.Authorization?.Scheme);
                jira.PermissionChecks.Add(request.RequestUri.Query);
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = JsonContent.Create(new
                    {
                        permissions = new Dictionary<string, object>
                        {
                            ["BROWSE_PROJECTS"] = new { havePermission = true },
                            ["CREATE_ISSUES"] = new { havePermission = true },
                            ["ADD_COMMENTS"] = new { havePermission = jira.CanComment },
                            ["TRANSITION_ISSUES"] = new { havePermission = true },
                        },
                    }),
                });
            }
            calls.Add("intento sin validar");
            Assert.Equal("PlatformJira", name);
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal(Site + "/rest/api/3/myself", request.RequestUri!.AbsoluteUri);
            Assert.Equal("Basic", request.Headers.Authorization?.Scheme);
            var token = Assert.Single(new[] { First, Next, Invalid }, item =>
                Convert.ToBase64String(Encoding.UTF8.GetBytes($"{Email}:{item}")) == request.Headers.Authorization?.Parameter);
            calls[^1] = token;
            return Task.FromResult(token == Invalid
                ? new HttpResponseMessage(HttpStatusCode.Unauthorized)
                : new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(new { accountId = "usuario-ficticio", active = true }) });
        }
    }
}

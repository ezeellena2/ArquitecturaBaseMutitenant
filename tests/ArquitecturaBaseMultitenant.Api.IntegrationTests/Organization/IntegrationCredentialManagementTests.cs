using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Interfaces.Persistence;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Models;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Integrations;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Organization;

[Collection(ApiTestGroup.Name)]
public sealed class IntegrationCredentialManagementTests(ApiFactory factory)
{
    private const string Organization = "/api/organization/integrations";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_secret_is_issued_once_and_rotation_and_revocation_keep_a_single_current_state()
    {
        using var client = CreateClient();
        var tenantId = await StartOrganizationAsync(client, "Credenciales MCP");
        using var disabled = await client.GetAsync(Organization, Ct);
        Assert.Equal(HttpStatusCode.NotFound, disabled.StatusCode);
        await EnableAsync(tenantId);

        var ownerRoleId = await FindOwnerRoleIdAsync(tenantId);
        using var ownerDenied = await PostAsync(client, Organization,
            new { name = "Dueño", expiresInDays = 90, roles = new[] { new { roleId = ownerRoleId } } });
        await HasCodeAsync(ownerDenied, HttpStatusCode.UnprocessableEntity, IntegrationCredentialErrors.OwnerRoleNotAllowedCode);

        var key = Guid.CreateVersion7();
        var request = new { name = "ERP", expiresInDays = 90, roles = Array.Empty<object>() };
        using var created = await PostAsync(client, Organization, request, key);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.True(created.Headers.CacheControl?.NoStore);
        using var body = await created.Content.ReadFromJsonAsync<JsonDocument>(Ct);
        var issued = body!.RootElement;
        var id = issued.GetProperty("id").GetGuid();
        var version = issued.GetProperty("version").GetUInt32();
        var secret = issued.GetProperty("secret").GetString();
        Assert.True(IntegrationCredentialToken.TryReadPrefix(secret, out var oldPrefix));
        Assert.Equal(secret![^4..], issued.GetProperty("last4").GetString());

        var path = $"{Organization}/{id:D}";
        using var detail = await client.GetFromJsonAsync<JsonDocument>(path, Ct);
        Assert.False(detail!.RootElement.TryGetProperty("secret", out _));
        using var replay = await PostAsync(client, Organization, request, key);
        await HasCodeAsync(replay, HttpStatusCode.Conflict, IntegrationCredentialErrors.SecretAlreadyIssuedCode);
        await AssertNoBufferedSecretAsync(key);
        using var duplicate = await PostAsync(client, Organization, request);
        await HasCodeAsync(duplicate, HttpStatusCode.Conflict, IntegrationCredentialErrors.NameTakenCode);

        var rotationKey = Guid.CreateVersion7();
        var rotation = new { expiresInDays = 180, version };
        using var rotated = await PostAsync(client, path + "/rotate", rotation, rotationKey);
        Assert.Equal(HttpStatusCode.OK, rotated.StatusCode);
        using var rotatedBody = await rotated.Content.ReadFromJsonAsync<JsonDocument>(Ct);
        Assert.True(IntegrationCredentialToken.TryReadPrefix(rotatedBody!.RootElement.GetProperty("secret").GetString(), out var prefix));
        Assert.False(string.Equals(oldPrefix, prefix, StringComparison.Ordinal));
        using var rotatedReplay = await PostAsync(client, path + "/rotate", rotation, rotationKey);
        await HasCodeAsync(rotatedReplay, HttpStatusCode.Conflict, IntegrationCredentialErrors.SecretAlreadyIssuedCode);
        // Crearla y rotarla dejan, cada una, el aviso para su última semana. Repetir el pedido no deja otro.
        var nowUtc = factory.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var notices = await ScheduledNotices.ListAsync<CheckIntegrationCredentialExpiries>(factory, "integrations.check-credential-expiries",
            notice => notice.TenantId == tenantId, Ct);
        Assert.Equal(2, notices.Count);
        Assert.InRange(notices[0].DeliverAtUtc, nowUtc.AddDays(83).AddMinutes(-5), nowUtc.AddDays(83).AddMinutes(1));
        Assert.InRange(notices[1].DeliverAtUtc, nowUtc.AddDays(173).AddMinutes(-5), nowUtc.AddDays(173).AddMinutes(1));

        await using var global = factory.Services.CreateAsyncScope();
        var directory = global.ServiceProvider.GetRequiredService<IIntegrationCredentialSecretReader>();
        Assert.Null(await directory.FindByPrefixAsync(oldPrefix, Ct));
        Assert.NotNull(await directory.FindByPrefixAsync(prefix, Ct));
        var updatedVersion = rotatedBody.RootElement.GetProperty("version").GetUInt32();
        using var stale = await client.PutAsJsonAsync(path,
            new { name = "Viejo", version, roles = Array.Empty<object>() }, Ct);
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);

        var outcomes = await Task.WhenAll(PostAsync(client, path + "/revoke", new { version = updatedVersion }),
            PostAsync(client, path + "/rotate", new { expiresInDays = 30, version = updatedVersion }));
        using var revoke = outcomes[0];
        using var competingRotation = outcomes[1];
        Assert.Single(outcomes, response => response.StatusCode == HttpStatusCode.Conflict);
        Assert.Single(outcomes, response => response.IsSuccessStatusCode);
        if (revoke.StatusCode == HttpStatusCode.Conflict)
        {
            using var winner = await competingRotation.Content.ReadFromJsonAsync<JsonDocument>(Ct);
            using var retry = await PostAsync(client, path + "/revoke",
                new { version = winner!.RootElement.GetProperty("version").GetUInt32() });
            Assert.Equal(HttpStatusCode.NoContent, retry.StatusCode);
        }

        using var retired = await client.GetFromJsonAsync<JsonDocument>(path, Ct);
        Assert.Equal("revoked", retired!.RootElement.GetProperty("status").GetString());
        using var refused = await PostAsync(client, path + "/rotate",
            new { expiresInDays = 90, version = retired.RootElement.GetProperty("version").GetUInt32() });
        await HasCodeAsync(refused, HttpStatusCode.Conflict, IntegrationCredentialErrors.AlreadyRevokedCode);
    }

    [Fact]
    public async Task The_operator_uses_the_integration_permission_and_audits_the_requested_change()
    {
        using var owner = CreateClient();
        var tenantId = await StartOrganizationAsync(owner, "Integración a pedido");
        using var operatorClient = CreateClient();
        var account = await AccountJourney.RegisterAsync(factory, operatorClient, Ct);
        await PlatformOperators.GrantAsync(factory.Services, account.UserId, [PlatformPermissions.Integrations.Manage], Ct);
        await AccountJourney.AuthorizeAsync(operatorClient, "platform", Ct);

        var path = $"/api/platform/tenants/{tenantId:D}/integrations";
        using var disabled = await operatorClient.GetAsync(path, Ct);
        await HasCodeAsync(disabled, HttpStatusCode.Conflict, IntegrationCredentialErrors.ModuleDisabledCode);
        await EnableAsync(tenantId);

        using var missingReason = await PostAsync(operatorClient, path,
            new { name = "Agente", expiresInDays = 90, roles = Array.Empty<object>() });
        Assert.Equal(HttpStatusCode.BadRequest, missingReason.StatusCode);
        var key = Guid.CreateVersion7();
        var request = new { name = "Agente", expiresInDays = 90, roles = Array.Empty<object>(), reason = "Pedido de la organización" };
        using var created = await PostAsync(operatorClient, path, request, key);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        using var replay = await PostAsync(operatorClient, path, request, key);
        await HasCodeAsync(replay, HttpStatusCode.Conflict, IntegrationCredentialErrors.SecretAlreadyIssuedCode);
        await AssertNoBufferedSecretAsync(key);

        await using var verify = factory.Services.CreateAsyncScope();
        var context = verify.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var action = await context.SecurityEvents.AsNoTracking().SingleAsync(row => row.TargetTenantId == tenantId
            && row.Type == SecurityEventType.IntegrationCredentialCreatedByOperator, Ct);
        Assert.Equal(request.reason, action.Reason);
        Assert.Equal(account.UserId, action.ActorId);
    }

    [Fact]
    public async Task A_manager_cannot_delegate_a_permission_they_do_not_hold()
    {
        using var owner = CreateClient();
        var tenantId = await StartOrganizationAsync(owner, "Delegación MCP");
        await EnableAsync(tenantId);
        using var manager = CreateClient();
        var account = await AccountJourney.RegisterAsync(factory, manager, Ct);
        var memberId = await OrganizationJourney.AddActiveMemberAsync(factory, tenantId, account.UserId, Ct);
        var highRole = await SeedManagerRolesAsync(tenantId, memberId);
        await AccountJourney.AuthorizeAsync(manager, "business", Ct, tenantId);

        using var options = await manager.GetFromJsonAsync<JsonDocument>(Organization + "/roles", Ct);
        Assert.DoesNotContain(options!.RootElement.GetProperty("items").EnumerateArray(),
            role => role.GetProperty("id").GetGuid() == highRole);
        using var rejected = await PostAsync(manager, Organization,
            new { name = "Transferencia indebida", expiresInDays = 90, roles = new[] { new { roleId = highRole } } });
        await HasCodeAsync(rejected, HttpStatusCode.Forbidden, RoleErrors.PermissionsNotHeld.Code);
    }

    [Fact]
    public async Task Replays_a_committed_mcp_write_after_its_transport_completion_was_lost()
    {
        using var owner = CreateClient();
        var tenantId = await StartOrganizationAsync(owner, "Escrituras MCP recuperables");
        await EnableAsync(tenantId);
        using var createdRole = await PostAsync(owner, "/api/roles", new
        {
            name = "Administración MCP",
            scope = "Organization",
            permissions = new[] { Permissions.Roles.Manage, Permissions.Users.Read },
        });
        Assert.Equal(HttpStatusCode.Created, createdRole.StatusCode);
        var roleId = await createdRole.Content.ReadFromJsonAsync<Guid>(Ct);
        using var createdCredential = await PostAsync(owner, Organization, new
        {
            name = "Agente recuperable",
            expiresInDays = 90,
            roles = new[] { new { roleId } },
        });
        Assert.Equal(HttpStatusCode.Created, createdCredential.StatusCode);
        using var body = await createdCredential.Content.ReadFromJsonAsync<JsonDocument>(Ct);
        var credentialId = body!.RootElement.GetProperty("id").GetGuid();
        var secret = body.RootElement.GetProperty("secret").GetString();

        var store = new InterruptedCompletionStore(factory.Services.GetRequiredService<IIdempotencyStore>());
        await using var host = factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.AddSingleton<IIdempotencyStore>(store)));
        using var mcp = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        mcp.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", secret);
        mcp.DefaultRequestHeaders.Accept.ParseAdd("application/json, text/event-stream");
        var key = Guid.CreateVersion7();
        var write = new { name = "Lectura recuperada", scope = "Organization", permissions = new[] { Permissions.Users.Read }, idempotencyKey = key };

        using var interrupted = await CallRoleToolAsync(mcp, write);
        Assert.NotEqual(Guid.Empty, store.InterruptedReservationId);
        var before = await ReadCreatedRoleAsync(owner, "Lectura recuperada");
        // Pierde la fila de recepción después de que el caso de uso confirmó la escritura.
        await store.ReleaseAsync(store.InterruptedReservationId, Ct);

        using var retry = await CallRoleToolAsync(mcp, write);
        retry.EnsureSuccessStatusCode();
        using var reply = await ReadMcpReplyAsync(retry);
        var replay = reply.RootElement.GetProperty("result").GetProperty("structuredContent");
        Assert.True(replay.TryGetProperty("id", out var id), "El vínculo durable devuelve el id original sin una reserva de transporte.");
        Assert.Equal(before, id.GetGuid());
        Assert.Equal(before, await ReadCreatedRoleAsync(owner, "Lectura recuperada"));

        using var changed = await CallRoleToolAsync(mcp, write with { name = "Otro cuerpo" });
        using var rejection = await ReadMcpReplyAsync(changed);
        Assert.Equal("Request.IdempotencyKeyReused",
            rejection.RootElement.GetProperty("result").GetProperty("structuredContent").GetProperty("code").GetString());
        await using var verification = factory.Services.CreateAsyncScope();
        using var lease = verification.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        var db = verification.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Equal(credentialId, await db.DurableIdempotencyBindings.AsNoTracking().Where(row => row.Key == key)
            .Select(row => row.OwnerUserId).SingleAsync(Ct));
    }

    private static async Task<Guid> ReadCreatedRoleAsync(HttpClient client, string name)
    {
        using var list = await client.GetFromJsonAsync<JsonDocument>("/api/roles/paged?search=" + Uri.EscapeDataString(name), Ct);
        var row = Assert.Single(list!.RootElement.GetProperty("items").EnumerateArray());
        return row.GetProperty("id").GetGuid();
    }

    private static Task<HttpResponseMessage> CallRoleToolAsync<T>(HttpClient client, T arguments) =>
        client.PostAsJsonAsync("/mcp", new { jsonrpc = "2.0", id = 1, method = "tools/call", @params = new { name = "roles_create_v1", arguments } }, Ct);

    private static async Task<JsonDocument> ReadMcpReplyAsync(HttpResponseMessage response)
    {
        var message = await response.Content.ReadAsStringAsync(Ct);
        if (response.Content.Headers.ContentType?.MediaType == "text/event-stream")
            message = message.Split('\n', StringSplitOptions.RemoveEmptyEntries).Last(line => line.StartsWith("data:", StringComparison.Ordinal))[5..];
        return JsonDocument.Parse(message);
    }

    private sealed class InterruptedCompletionStore(IIdempotencyStore inner) : IIdempotencyStore
    {
        internal Guid InterruptedReservationId { get; private set; }

        public Task<IdempotencyReservation> ReserveAsync(Guid? tenantId, Guid ownerId, Guid key, string bodyHash, string route,
            CancellationToken ct) => inner.ReserveAsync(tenantId, ownerId, key, bodyHash, route, ct);

        public Task CompleteReferenceAsync(Guid id, IdempotentReference reference, CancellationToken ct)
        {
            if (InterruptedReservationId == Guid.Empty && reference.Kind == "mcp.role")
            {
                InterruptedReservationId = id;
                throw new IOException("The MCP transport completion was interrupted.");
            }
            return inner.CompleteReferenceAsync(id, reference, ct);
        }

        public Task CompleteAsync(Guid id, int statusCode, string responseBody, string? responseLocation, CancellationToken ct) =>
            inner.CompleteAsync(id, statusCode, responseBody, responseLocation, ct);

        public Task ReleaseAsync(Guid id, CancellationToken ct) => inner.ReleaseAsync(id, ct);

        public Task<int> CleanupExpiredAsync(CancellationToken ct) => inner.CleanupExpiredAsync(ct);
    }

    private async Task<Guid> StartOrganizationAsync(HttpClient client, string name)
    {
        var owner = await AccountJourney.RegisterAsync(factory, client, Ct);
        var tenantId = await OrganizationJourney.StageAsync(factory, owner, name, Ct);
        await AccountJourney.AuthorizeAsync(client, "business", Ct, tenantId);
        return tenantId;
    }

    private HttpClient CreateClient() =>
        factory.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });

    private async Task EnableAsync(Guid tenantId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            services.GetRequiredService<ITenantFeatureRepository>().Add(
                TenantFeature.Create(tenantId, IntegrationsFeature.Key, true, TenantFeatureSource.Manual, null).Value);
            services.GetRequiredService<ISecurityEventRepository>().Add(SecurityEvent.ForTenantFeatures(
                AuditActorKind.System, Guid.Empty, tenantId, "Habilitación en la prueba de integraciones",
                services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime));
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
    }

    private async Task<Guid> FindOwnerRoleIdAsync(Guid tenantId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        return await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Roles
            .Where(role => role.Name == SystemRoles.TenantAdmin).Select(role => role.Id).SingleAsync(Ct);
    }

    private async Task<Guid> SeedManagerRolesAsync(Guid tenantId, Guid memberId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var context = services.GetRequiredService<ApplicationDbContext>();
        var manager = Role.Create("Administra integraciones", null, RoleScope.Organization, null,
            [Permissions.Integrations.Manage]).Value;
        var privileged = Role.Create("Administra usuarios", null, RoleScope.Organization, null,
            [Permissions.Users.Manage]).Value;
        var assignment = RoleAssignment.Assign(memberId, manager.Id, manager.Scope, manager.CompanyId, null).Value;
        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            context.Roles.AddRange(manager, privileged);
            context.RoleAssignments.Add(assignment);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        return privileged.Id;
    }

    private static async Task<HttpResponseMessage> PostAsync<T>(HttpClient client, string path, T payload, Guid? key = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(payload) };
        request.Headers.Add("Idempotency-Key", (key ?? Guid.CreateVersion7()).ToString("D"));
        return await client.SendAsync(request, Ct);
    }

    private static async Task HasCodeAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        using var problem = await response.Content.ReadFromJsonAsync<JsonDocument>(Ct);
        Assert.Equal(code, problem!.RootElement.GetProperty("code").GetString());
        Assert.False(problem.RootElement.TryGetProperty("secret", out _));
    }

    private async Task AssertNoBufferedSecretAsync(Guid key)
    {
        await using var connection = new NpgsqlConnection(factory.AdminConnectionString);
        await connection.OpenAsync(Ct);
        await using var query = new NpgsqlCommand("""
            SELECT count(*) FROM platform."IdempotencyKeys"
            WHERE "Key" = @key AND "ResponseBody" IS NOT NULL
            """, connection);
        query.Parameters.AddWithValue("key", key);
        Assert.Equal(0L, await query.ExecuteScalarAsync(Ct));
    }
}

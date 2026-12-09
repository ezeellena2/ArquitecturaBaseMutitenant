using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Interfaces.Persistence;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Models;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Integrations;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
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

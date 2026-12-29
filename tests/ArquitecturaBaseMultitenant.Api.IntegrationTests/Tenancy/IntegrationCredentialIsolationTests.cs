using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Interfaces.Services;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Models;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Integrations;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Tenancy;

[Collection(ApiTestGroup.Name)]
public sealed class IntegrationCredentialIsolationTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_runtime_role_cannot_read_another_organization_or_move_rows()
    {
        var first = await SeedAsync("Alfa MCP", "alfa008X");
        var second = await SeedAsync("Beta MCP", "beta008Y");
        await using var connection = await RuntimeRoleConnection.OpenAsync(factory.RuntimeConnectionString, first.Id, Ct);
        await using var visible = new NpgsqlCommand("""
            SELECT (SELECT count(*) FROM tenant."IntegrationCredentials" WHERE "TenantId" = @scope),
                   (SELECT count(*) FROM tenant."IntegrationCredentialRoles" WHERE "TenantId" = @scope)
            """, connection);
        visible.Parameters.AddWithValue("scope", second.Id);
        await using (var reader = await visible.ExecuteReaderAsync(Ct))
        {
            Assert.True(await reader.ReadAsync(Ct));
            Assert.Equal(0, reader.GetInt64(0));
            Assert.Equal(0, reader.GetInt64(1));
        }

        visible.Parameters["scope"].Value = first.Id;
        await using (var reader = await visible.ExecuteReaderAsync(Ct))
        {
            Assert.True(await reader.ReadAsync(Ct));
            Assert.Equal(1, reader.GetInt64(0));
            Assert.Equal(1, reader.GetInt64(1));
        }

        await using var move = new NpgsqlCommand("""
            UPDATE tenant."IntegrationCredentials" SET "TenantId" = @foreign WHERE "TenantId" = @own
            """, connection);
        move.Parameters.AddWithValue("own", first.Id);
        move.Parameters.AddWithValue("foreign", second.Id);
        var blocked = await Assert.ThrowsAsync<PostgresException>(() => move.ExecuteNonQueryAsync(Ct));
        Assert.Equal(PostgresErrorCodes.CheckViolation, blocked.SqlState);
    }

    [Fact]
    public async Task The_authentication_index_is_global_but_writes_use_the_current_scope()
    {
        const string prefix = "global7X";
        var tenant = await SeedAsync("Índice MCP", prefix);
        await using var global = factory.Services.CreateAsyncScope();
        var search = global.ServiceProvider.GetRequiredService<IIntegrationCredentialSecretReader>();
        var key = await search.FindByPrefixAsync(prefix, Ct);
        Assert.NotNull(key);
        Assert.Equal(tenant.Id, key.TenantId);
        Assert.Null(key.LastUsedAtUtc);

        using var scope = global.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenant.Id);
        var nowUtc = global.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var writes = global.ServiceProvider.GetRequiredService<IIntegrationCredentialSecretRepository>();
        var unitOfWork = global.ServiceProvider.GetRequiredService<IUnitOfWork>();
        await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            await writes.RecordUseAsync(key.CredentialId, "badPreFX", nowUtc, ct);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        Assert.Null((await search.FindByPrefixAsync(prefix, Ct))!.LastUsedAtUtc);

        foreach (var seconds in new[] { 0, 59, 60, 61 })
        {
            var instant = nowUtc.AddSeconds(seconds);
            await unitOfWork.ExecuteInTransactionAsync(async ct =>
            {
                await writes.RecordUseAsync(key.CredentialId, prefix, instant, ct);
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
            var expected = seconds < 60 ? nowUtc : nowUtc.AddMinutes(1);
            var use = (await search.FindByPrefixAsync(prefix, Ct))!.LastUsedAtUtc;
            Assert.InRange(use!.Value, expected.AddMilliseconds(-1), expected.AddMilliseconds(1));
        }
    }

    [Fact]
    public async Task Activity_refreshes_a_use_older_than_one_minute_before_the_next_hour()
    {
        const string prefix = "minute8X";
        var tenant = await SeedAsync("Último uso", prefix);
        await using var global = factory.Services.CreateAsyncScope();
        var services = global.ServiceProvider;
        using var scope = services.GetRequiredService<ITenantScope>().Enter(tenant.Id);
        var search = services.GetRequiredService<IIntegrationCredentialSecretReader>();
        var key = (await search.FindByPrefixAsync(prefix, Ct))!;
        var nowUtc = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var previous = nowUtc.AddSeconds(-61);
        var writes = services.GetRequiredService<IIntegrationCredentialSecretRepository>();
        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            await writes.RecordUseAsync(key.CredentialId, prefix, previous, ct);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);

        var activity = services.GetRequiredService<IIntegrationCredentialActivityService>();
        await activity.RecordUseAsync(key.CredentialId, prefix, previous, Ct);
        Assert.True((await search.FindByPrefixAsync(prefix, Ct))!.LastUsedAtUtc >= nowUtc.AddMilliseconds(-1));
    }

    [Fact]
    public async Task Mcp_challenges_only_its_post_and_hides_the_disabled_module()
    {
        const string prefix = "kan341X1";
        var suffix = new string('A', ISecureTokenGenerator.TokenLength);
        var token = IntegrationCredentialToken.Compose(prefix, suffix);
        await SeedAsync("MCP apagado", prefix, token);

        using var client = factory.CreateClient(new() { AllowAutoRedirect = false });
        using var get = await client.GetAsync("/mcp", Ct);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, get.StatusCode);
        foreach (var bearer in new string?[] { null, "not-an-integration", IntegrationCredentialToken.Compose(prefix, new string('B', suffix.Length)) })
        {
            using var request = PostMcp(bearer);
            using var result = await client.SendAsync(request, Ct);
            Assert.Equal(HttpStatusCode.Unauthorized, result.StatusCode);
            var body = await result.Content.ReadFromJsonAsync<JsonElement>(Ct);
            Assert.Equal(IntegrationCredentialErrors.InvalidCode, body.GetProperty("code").GetString());
            Assert.NotEmpty(body.GetProperty("traceId").GetString()!);
        }
        using var valid = PostMcp(token);
        using var disabled = await client.SendAsync(valid, Ct);
        Assert.Equal(HttpStatusCode.NotFound, disabled.StatusCode);
        Assert.True(disabled.Headers.CacheControl?.NoStore);
    }

    [Fact]
    public async Task Mcp_lists_live_permissions_without_session_affinity_and_shares_the_credential_quota()
    {
        const string prefix = "kan341R2";
        var token = IntegrationCredentialToken.Compose(prefix, new string('C', ISecureTokenGenerator.TokenLength));
        var tenant = await SeedAsync("MCP activo", prefix, token);
        await EnableMcpAsync(tenant.Id);
        var limits = TestRateLimits.Unlimited with { IntegrationCall = new(2, 3600) };
        await TestRateLimits.SetAsync(factory.Services, limits, Ct);
        try
        {
            using var first = factory.CreateClient(new() { AllowAutoRedirect = false });
            await using var replica = factory.WithWebHostBuilder(_ => { });
            using var second = replica.CreateClient(new() { AllowAutoRedirect = false });
            using var init = PostMcp(token, "initialize", new
            {
                protocolVersion = "2025-11-25",
                capabilities = new { },
                clientInfo = new { name = "kan341-test", version = "1.0.0" },
            });
            using var reply = await first.SendAsync(init, Ct);
            Assert.Equal(HttpStatusCode.OK, reply.StatusCode);
            Assert.False(reply.Headers.Contains("Mcp-Session-Id"));

            using var list = PostMcp(token);
            using var response = await second.SendAsync(list, Ct);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var body = await response.Content.ReadAsStringAsync(Ct);
            Assert.Contains("org_users_v1", body, StringComparison.Ordinal);
            Assert.DoesNotContain("org_audit_v1", body, StringComparison.Ordinal);
            Assert.DoesNotContain("roles_create_v1", body, StringComparison.Ordinal);

            using var excessive = PostMcp(token);
            using var limited = await first.SendAsync(excessive, Ct);
            Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
            Assert.NotNull(limited.Headers.RetryAfter);
        }
        finally
        {
            await TestRateLimits.SetAsync(factory.Services, TestRateLimits.Unlimited, Ct);
        }
    }

    [Fact]
    public async Task Mcp_feedback_accepts_a_visible_tool_and_rejects_out_of_scope_tools_and_blank_details()
    {
        const string prefix = "kan341F8";
        var token = IntegrationCredentialToken.Compose(prefix, new string('D', ISecureTokenGenerator.TokenLength));
        var tenant = await SeedAsync("MCP comentarios", prefix, token);
        await EnableMcpAsync(tenant.Id);
        using var client = factory.CreateClient(new() { AllowAutoRedirect = false });
        foreach (var (tool, detail, expected) in new[]
        {
            ("org_audit_v1", "Una capacidad no disponible", "Validation.Failed"),
            ("org_users_v1", "", "Validation.Failed"),
            ("org_users_v1", "Agreguen un ejemplo de estado", "received"),
        })
        {
            using var request = PostMcp(token, "tools/call", new
            {
                name = "submit_feedback_v1",
                arguments = new { kind = "unclear", tool, detail },
            });
            using var result = await client.SendAsync(request, Ct);
            Assert.Equal(HttpStatusCode.OK, result.StatusCode);
            var body = await result.Content.ReadAsStringAsync(Ct);
            Assert.Contains(expected, body, StringComparison.Ordinal);
        }
    }

    private async Task EnableMcpAsync(Guid tenantId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            var now = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
            services.GetRequiredService<ITenantFeatureRepository>().Add(
                TenantFeature.Create(tenantId, IntegrationsFeature.Key, true, TenantFeatureSource.Manual, null).Value);
            services.GetRequiredService<ISecurityEventRepository>().Add(SecurityEvent.ForTenantFeatures(
                AuditActorKind.System, Guid.Empty, tenantId, "Habilitación MCP para el test", now));
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
    }

    private static HttpRequestMessage PostMcp(string? token, string method = "tools/list", object? arguments = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/mcp")
        {
            Content = JsonContent.Create(new { jsonrpc = "2.0", id = 1, method, @params = arguments }),
        };
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));
        if (token is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return request;
    }

    private async Task<Tenant> SeedAsync(string name, string prefix, string? token = null)
    {
        var organization = Tenant.CreateBusiness(name, requiresApproval: false);
        Assert.True(organization.Activate().IsSuccess);
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenantScope = services.GetRequiredService<ITenantScope>().Enter(organization.Id);
        var context = services.GetRequiredService<ApplicationDbContext>();
        var nowUtc = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var expiresAtUtc = nowUtc.AddDays(30);
        var hash = token is null ? new byte[32]
            : Convert.FromHexString(services.GetRequiredService<ISecureTokenGenerator>().Hash(token));
        var credential = IntegrationCredential.Create("Datos de prueba", null, prefix, "TEST", expiresAtUtc,
            Guid.CreateVersion7(), IntegrationCredentialCreatorKind.User);
        var role = Role.Create("Lectura de prueba", null, RoleScope.Organization, null, [Permissions.Users.Read]).Value;
        var assignment = IntegrationCredentialRole.Assign(credential.Id, role.Id, role.Scope, role.CompanyId, role.Name, null).Value;

        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            context.Tenants.Add(organization);
            context.Roles.Add(role);
            context.Set<IntegrationCredential>().Add(credential);
            context.Set<IntegrationCredentialRole>().Add(assignment);
            services.GetRequiredService<IIntegrationCredentialSecretRepository>()
                .Add(IntegrationCredentialSecret.Create(organization.Id, credential.Id, prefix, hash, expiresAtUtc));
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        return organization;
    }
}

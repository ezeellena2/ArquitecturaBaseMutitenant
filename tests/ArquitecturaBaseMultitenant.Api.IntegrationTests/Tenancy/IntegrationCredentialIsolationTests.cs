using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Integrations;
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

        foreach (var instant in new[] { nowUtc, nowUtc.AddMinutes(15) })
        {
            await unitOfWork.ExecuteInTransactionAsync(async ct =>
            {
                await writes.RecordUseAsync(key.CredentialId, prefix, instant, ct);
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
        }

        var use = (await search.FindByPrefixAsync(prefix, Ct))!.LastUsedAtUtc;
        Assert.InRange(use!.Value, nowUtc.AddMilliseconds(-1), nowUtc.AddMilliseconds(1));
    }

    private async Task<Tenant> SeedAsync(string name, string prefix)
    {
        var organization = Tenant.CreateBusiness(name, requiresApproval: false);
        Assert.True(organization.Activate().IsSuccess);
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenantScope = services.GetRequiredService<ITenantScope>().Enter(organization.Id);
        var context = services.GetRequiredService<ApplicationDbContext>();
        var nowUtc = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var expiresAtUtc = nowUtc.AddDays(30);
        var credential = IntegrationCredential.Create("Datos de prueba", null, prefix, "TEST", expiresAtUtc,
            Guid.CreateVersion7(), IntegrationCredentialCreatorKind.User);
        var role = Role.Create("Lectura de prueba", null, RoleScope.Organization, null, []).Value;
        var assignment = IntegrationCredentialRole.Assign(credential.Id, role.Id, role.Scope, role.CompanyId, role.Name, null).Value;

        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            context.Tenants.Add(organization);
            context.Roles.Add(role);
            context.Set<IntegrationCredential>().Add(credential);
            context.Set<IntegrationCredentialRole>().Add(assignment);
            services.GetRequiredService<IIntegrationCredentialSecretRepository>()
                .Add(IntegrationCredentialSecret.Create(organization.Id, credential.Id, prefix, new byte[32], expiresAtUtc));
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        return organization;
    }
}

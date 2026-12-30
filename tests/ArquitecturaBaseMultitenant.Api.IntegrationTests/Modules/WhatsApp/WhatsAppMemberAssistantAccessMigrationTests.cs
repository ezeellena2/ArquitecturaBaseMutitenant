using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>El permiso privado no cruza organizaciones y una reversión no puede perderlo.</summary>
public sealed class WhatsAppMemberAssistantAccessMigrationTests
{
    [Fact]
    public async Task Upgrade_is_reversible_until_a_member_consents_and_runtime_can_only_revoke_in_its_organization()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var isolated = ApiFactory.ForSchemaMigration();
        await isolated.InitializeAsync();
        await using var db = new DesignTimeApplicationDbContextFactory().CreateDbContext([]);
        db.Database.SetConnectionString(isolated.AdminConnectionString);
        var migrator = db.GetService<IMigrator>();
        var migrations = db.Database.GetMigrations().ToArray();
        var index = Array.FindIndex(migrations, name => name.EndsWith("_WhatsAppMemberAssistantAccess", StringComparison.Ordinal));
        Assert.True(index > 0);
        await migrator.MigrateAsync(migrations[index - 1], ct);
        Assert.False(await InstalledAsync());
        await migrator.MigrateAsync(migrations[index], ct);
        Assert.True(await InstalledAsync());
        var tenant = Guid.CreateVersion7();
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO platform."Tenants" ("Id", "Name", "Kind", "Status", "RegistrationSource")
            VALUES ({tenant}, 'Permiso de prueba', 'Business', 'Active', 'Platform')
            """, ct);
        await using var own = await RuntimeRoleConnection.OpenAsync(isolated.RuntimeConnectionString, tenant, ct);
        await using var other = await RuntimeRoleConnection.OpenAsync(isolated.RuntimeConnectionString, Guid.CreateVersion7(), ct);
        await using var none = await RuntimeRoleConnection.OpenAsync(isolated.RuntimeConnectionString, null, ct);
        const string insert = """
            INSERT INTO tenant."WhatsAppMemberAssistantAccesses"
            ("TenantId","Id","UserId","PeriodId","PhoneId","Ending","NoticeVersion","AllowedAtUtc","CreatedAtUtc")
            VALUES (@org,gen_random_uuid(),gen_random_uuid(),gen_random_uuid(),gen_random_uuid(),'0001','v1',now(),now())
            """;
        await using var create = new NpgsqlCommand(insert, own);
        create.Parameters.AddWithValue("org", tenant);
        Assert.Equal(1, await create.ExecuteNonQueryAsync(ct));
        await using var foreign = new NpgsqlCommand(insert, other);
        foreign.Parameters.AddWithValue("org", tenant);
        var denied = await Assert.ThrowsAsync<PostgresException>(() => foreign.ExecuteNonQueryAsync(ct));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, denied.SqlState);
        await AssertHiddenAsync(none, ct);
        await AssertHiddenAsync(other, ct);
        var error = await Assert.ThrowsAsync<PostgresException>(() => migrator.MigrateAsync(migrations[index - 1], ct));
        Assert.Equal(PostgresErrorCodes.RaiseException, error.SqlState);
        Assert.True(await InstalledAsync());
        await using var revoke = new NpgsqlCommand("""DELETE FROM tenant."WhatsAppMemberAssistantAccesses" WHERE "TenantId" = @org""", own);
        revoke.Parameters.AddWithValue("org", tenant);
        Assert.Equal(1, await revoke.ExecuteNonQueryAsync(ct));

        Task<bool> InstalledAsync() => db.Database.SqlQuery<bool>($"""
            SELECT EXISTS (SELECT FROM pg_class WHERE relnamespace = 'tenant'::regnamespace
                AND relname = 'WhatsAppMemberAssistantAccesses' AND relrowsecurity AND relforcerowsecurity) AS "Value"
            """).SingleAsync(ct);
    }

    private static async Task AssertHiddenAsync(NpgsqlConnection connection, CancellationToken ct)
    {
        await using var read = new NpgsqlCommand("""SELECT count(*) FROM tenant."WhatsAppMemberAssistantAccesses" """, connection);
        Assert.Equal(0L, await read.ExecuteScalarAsync(ct));
        await using var revoke = new NpgsqlCommand("""DELETE FROM tenant."WhatsAppMemberAssistantAccesses" """, connection);
        Assert.Equal(0, await revoke.ExecuteNonQueryAsync(ct));
    }
}

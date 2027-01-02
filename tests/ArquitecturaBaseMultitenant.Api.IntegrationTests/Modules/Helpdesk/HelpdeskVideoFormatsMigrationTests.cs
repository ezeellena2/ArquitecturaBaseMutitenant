using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;

/// <summary>Un permiso de la versión anterior sigue siendo MP4, y volver atrás se niega solo si hay otro formato a medio subir.</summary>
public sealed class HelpdeskVideoFormatsMigrationTests
{
    [Fact]
    public async Task Prior_grants_stay_mp4_and_rollback_waits_for_other_pending_formats()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var isolated = ApiFactory.ForSchemaMigration();
        await isolated.InitializeAsync();
        await using var db = new DesignTimeApplicationDbContextFactory().CreateDbContext([]);
        db.Database.SetConnectionString(isolated.AdminConnectionString);
        var migrator = db.GetService<IMigrator>();
        var migrations = db.Database.GetMigrations().ToArray();
        var index = Array.FindIndex(migrations, name => name.EndsWith("_HelpdeskVideoFormats", StringComparison.Ordinal));
        Assert.True(index > 0);
        var previous = migrations[index - 1];
        await migrator.MigrateAsync(previous, ct);
        var tenant = Guid.CreateVersion7();
        await RunAsync(db, tenant, $"""
            INSERT INTO platform."Tenants" ("Id","Name","Kind","Status","RegistrationSource")
            VALUES ({tenant},'Prueba de formatos','Business','Active','SelfService')
            """, ct);
        await WriteAsPreviousVersionAsync(db, tenant, ct);
        await migrator.MigrateAsync(migrations[index], ct);
        await WriteAsPreviousVersionAsync(db, tenant, ct);
        Assert.Equal(["video/mp4", "video/mp4"], await TypesAsync(db, tenant, ct));

        await RunAsync(db, tenant, $"""
            UPDATE tenant."HelpdeskVideoGrants" SET "MediaType" = 'video/webm' WHERE "TenantId" = {tenant}
            """, ct);
        var error = await Assert.ThrowsAsync<PostgresException>(() => migrator.MigrateAsync(previous, ct));
        Assert.Equal("Cannot remove the format of pending helpdesk videos", error.MessageText);
        Assert.Equal(["video/webm", "video/webm"], await TypesAsync(db, tenant, ct));

        await RunAsync(db, tenant, $"""
            UPDATE tenant."HelpdeskVideoGrants" SET "Consumed" = true WHERE "TenantId" = {tenant}
            """, ct);
        await migrator.MigrateAsync(previous, ct);
        Assert.DoesNotContain(migrations[index], await db.Database.GetAppliedMigrationsAsync(ct));
        Assert.True(await db.Database.SqlQuery<bool>($"""
            SELECT relforcerowsecurity AS "Value" FROM pg_class WHERE oid = 'tenant."HelpdeskVideoGrants"'::regclass
            """).SingleAsync(ct));
    }

    private static Task WriteAsPreviousVersionAsync(ApplicationDbContext db, Guid tenant, CancellationToken ct) => RunAsync(db, tenant, $"""
        INSERT INTO tenant."HelpdeskVideoGrants" ("TenantId","Id","UserId","PeriodId","ChainId","Revision","ByteLength",
            "CreatedAtUtc","ExpiresAtUtc","Consumed")
        VALUES ({tenant},gen_random_uuid(),gen_random_uuid(),gen_random_uuid(),gen_random_uuid(),0,10,now(),now() + interval '1 hour',false)
        """, ct);

    private static async Task RunAsync(ApplicationDbContext db, Guid tenant, FormattableString sql, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlAsync($"SELECT set_config('app.tenant_id', {tenant.ToString()}, true)", ct);
        await db.Database.ExecuteSqlAsync(sql, ct);
        await transaction.CommitAsync(ct);
    }

    private static async Task<string[]> TypesAsync(ApplicationDbContext db, Guid tenant, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlAsync($"SELECT set_config('app.tenant_id', {tenant.ToString()}, true)", ct);
        return await db.Database.SqlQuery<string>($"""
            SELECT "MediaType" AS "Value" FROM tenant."HelpdeskVideoGrants" WHERE "TenantId" = {tenant}
            """).ToArrayAsync(ct);
    }
}

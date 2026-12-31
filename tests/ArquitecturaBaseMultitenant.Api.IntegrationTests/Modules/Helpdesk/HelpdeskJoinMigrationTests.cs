using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;

/// <summary>El tipo de mensaje no se deduce del texto y se conserva ante una reversión con adhesiones.</summary>
public sealed class HelpdeskJoinMigrationTests
{
    [Fact]
    public async Task Prior_writers_create_ordinary_replies_and_rollback_never_loses_a_join()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var isolated = ApiFactory.ForSchemaMigration();
        await isolated.InitializeAsync();
        await using var db = new DesignTimeApplicationDbContextFactory().CreateDbContext([]);
        db.Database.SetConnectionString(isolated.AdminConnectionString);
        Assert.False(db.Database.HasPendingModelChanges());
        var migrator = db.GetService<IMigrator>();
        var migrations = db.Database.GetMigrations().ToArray();
        var index = Array.FindIndex(migrations, name => name.EndsWith("_HelpdeskJoinMessage", StringComparison.Ordinal));
        Assert.True(index > 0);
        var previous = migrations[index - 1];
        Assert.EndsWith("_HelpdeskSimilarSearch", previous);
        await migrator.MigrateAsync(previous, ct);
        var tenant = Guid.CreateVersion7();
        await WriteAsPreviousVersionAsync(db, tenant, ct);
        await migrator.MigrateAsync(migrations[index], ct);
        await WriteAsPreviousVersionAsync(db, tenant, ct);
        await CheckAsync(db, tenant, false, ct);
        await migrator.MigrateAsync(previous, ct);
        await migrator.MigrateAsync(migrations[index], ct);
        await using (var transaction = await db.Database.BeginTransactionAsync(ct))
        {
            await db.Database.ExecuteSqlAsync($"""
                SELECT set_config('app.tenant_id', {tenant.ToString()}, true);
                UPDATE tenant."HelpdeskMessages" SET "IsJoin" = true
                WHERE "Id" = (SELECT "Id" FROM tenant."HelpdeskMessages" WHERE "TenantId" = {tenant} LIMIT 1);
                """, ct);
            await transaction.CommitAsync(ct);
        }
        var error = await Assert.ThrowsAsync<PostgresException>(() => migrator.MigrateAsync(previous, ct));
        Assert.Equal(PostgresErrorCodes.RaiseException, error.SqlState);
        Assert.Equal("Cannot remove the helpdesk join indicator", error.MessageText);
        Assert.Contains(migrations[index], await db.Database.GetAppliedMigrationsAsync(ct));
        await CheckAsync(db, tenant, true, ct);
    }

    private static async Task WriteAsPreviousVersionAsync(ApplicationDbContext db, Guid tenant, CancellationToken ct)
    {
        var request = Guid.CreateVersion7();
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO platform."Tenants" ("Id","Name","Kind","Status","RegistrationSource")
            VALUES ({tenant},'Prueba de adhesión','Business','Active','SelfService') ON CONFLICT DO NOTHING;
            SELECT set_config('app.tenant_id', {tenant.ToString()}, true);
            INSERT INTO tenant."HelpdeskRequests" ("TenantId","Id","AuthorId","AuthorPeriodId","Origin","Type",
                "Title","Description","Visibility","Status","CreatedAtUtc","StatusChangedAtUtc","LastChangedAtUtc",
                "DeliveryState","Attempts","Revision")
            VALUES ({tenant},{request},gen_random_uuid(),gen_random_uuid(),'Web','Problem','Prueba','Consulta',
                'Shared','Received',now(),now(),now(),'Pending',0,1);
            INSERT INTO tenant."HelpdeskMessages" ("TenantId","Id","RequestId","AuthorId","AuthorPeriodId","Text",
                "FromSupport","RequiresReopening","CreatedAtUtc","DeliveryState")
            VALUES ({tenant},gen_random_uuid(),{request},gen_random_uuid(),gen_random_uuid(),'A mí también me pasa.',
                false,false,now(),'Pending');
            """, ct);
        await transaction.CommitAsync(ct);
    }

    private static async Task CheckAsync(ApplicationDbContext db, Guid tenant, bool hasJoin, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlAsync($"SELECT set_config('app.tenant_id', {tenant.ToString()}, true)", ct);
        var types = await db.Database.SqlQuery<bool>($"""
            SELECT "IsJoin" AS "Value" FROM tenant."HelpdeskMessages" WHERE "TenantId" = {tenant} ORDER BY "IsJoin"
            """).ToArrayAsync(ct);
        Assert.Equal(new[] { false, hasJoin }, types);
        Assert.True(await db.Database.SqlQuery<bool>($"""
            SELECT relforcerowsecurity AS "Value" FROM pg_class WHERE oid = 'tenant."HelpdeskMessages"'::regclass
            """).SingleAsync(ct));
    }
}

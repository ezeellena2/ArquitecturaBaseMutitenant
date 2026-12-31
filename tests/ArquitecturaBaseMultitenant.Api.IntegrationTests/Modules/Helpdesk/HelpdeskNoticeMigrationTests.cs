using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;

/// <summary>La versión anterior sigue escribiendo participantes. Revertir nunca elimina preferencias ni silencios.</summary>
public sealed class HelpdeskNoticeMigrationTests
{
    [Fact]
    public async Task Prior_participants_start_unmuted_and_rollback_preserves_new_choices()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var isolated = ApiFactory.ForSchemaMigration();
        await isolated.InitializeAsync();
        await using var db = new DesignTimeApplicationDbContextFactory().CreateDbContext([]);
        db.Database.SetConnectionString(isolated.AdminConnectionString);
        Assert.False(db.Database.HasPendingModelChanges());
        var migrator = db.GetService<IMigrator>();
        var migrations = db.Database.GetMigrations().ToArray();
        var index = Array.FindIndex(migrations, name => name.EndsWith("_HelpdeskServiceNotices", StringComparison.Ordinal));
        Assert.True(index > 0);
        var previous = migrations[index - 1];
        Assert.EndsWith("_HelpdeskJoinMessage", previous);
        await migrator.MigrateAsync(previous, ct);
        var tenant = Guid.CreateVersion7();
        var request = Guid.CreateVersion7();
        var user = Guid.CreateVersion7();
        var period = Guid.CreateVersion7();
        await using (var tx = await db.Database.BeginTransactionAsync(ct))
        {
            await db.Database.ExecuteSqlAsync($"""
                INSERT INTO platform."Tenants" ("Id","Name","Kind","Status","RegistrationSource")
                VALUES ({tenant},'Avisos de prueba','Business','Active','SelfService');
                SELECT set_config('app.tenant_id', {tenant.ToString()}, true);
                INSERT INTO tenant."HelpdeskRequests" ("TenantId","Id","AuthorId","AuthorPeriodId","Origin","Type","Title",
                    "Description","Visibility","Status","CreatedAtUtc","StatusChangedAtUtc","LastChangedAtUtc","DeliveryState","Attempts","Revision")
                VALUES ({tenant},{request},{user},{period},'Web','Problem','Prueba','Consulta','Shared','Received',now(),now(),now(),'Pending',0,1);
                INSERT INTO tenant."HelpdeskParticipants" ("TenantId","RequestId","UserId","PeriodId")
                VALUES ({tenant},{request},{user},{period});
                """, ct);
            await tx.CommitAsync(ct);
        }

        await migrator.MigrateAsync(migrations[index], ct);
        await migrator.MigrateAsync(previous, ct);
        await migrator.MigrateAsync(migrations[index], ct);
        await using (var tx = await db.Database.BeginTransactionAsync(ct))
        {
            await db.Database.ExecuteSqlAsync($"SELECT set_config('app.tenant_id', {tenant.ToString()}, true)", ct);
            Assert.True(await db.Database.SqlQuery<bool>($"""
                SELECT "MutedUntilUtc" IS NULL AS "Value" FROM tenant."HelpdeskParticipants" WHERE "TenantId" = {tenant}
                """).SingleAsync(ct));
            await db.Database.ExecuteSqlAsync($"""
                INSERT INTO tenant."HelpdeskNoticePreferences" ("TenantId","UserId","PeriodId","Reply","Resolution","Reopening")
                VALUES ({tenant},{user},{period},false,true,false);
                """, ct);
            await tx.CommitAsync(ct);
        }
        var error = await Assert.ThrowsAsync<PostgresException>(() => migrator.MigrateAsync(previous, ct));
        Assert.Equal(PostgresErrorCodes.RaiseException, error.SqlState);
        Assert.Equal("Cannot remove helpdesk notice data", error.MessageText);
        Assert.Contains(migrations[index], await db.Database.GetAppliedMigrationsAsync(ct));
    }
}

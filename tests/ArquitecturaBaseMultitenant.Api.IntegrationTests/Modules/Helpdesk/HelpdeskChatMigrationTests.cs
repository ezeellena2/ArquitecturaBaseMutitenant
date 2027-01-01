using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;

/// <summary>La reversión solo es segura sin borradores y sin pedidos privados recibidos por el canal.</summary>
public sealed class HelpdeskChatMigrationTests
{
    [Fact]
    public async Task Upgrade_and_revert_guard_both_drafts_and_private_chat_orders()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var isolated = ApiFactory.ForSchemaMigration();
        await isolated.InitializeAsync();
        await using var db = new DesignTimeApplicationDbContextFactory().CreateDbContext([]);
        db.Database.SetConnectionString(isolated.AdminConnectionString);
        var migrator = db.GetService<IMigrator>();
        var migrations = db.Database.GetMigrations().ToArray();
        var index = Array.FindIndex(migrations, name => name.EndsWith("_HelpdeskChatDrafts", StringComparison.Ordinal));
        Assert.True(index > 0);
        var previous = migrations[index - 1];
        Assert.EndsWith("_ValidateHelpdeskVideoLimits", previous);
        var next = migrations[index + 1];
        Assert.EndsWith("_ValidateHelpdeskChatPrivacy", next);
        await migrator.MigrateAsync(previous, ct);
        await migrator.MigrateAsync(next, ct);
        await migrator.MigrateAsync(previous, ct);
        await migrator.MigrateAsync(next, ct);

        var id = Guid.NewGuid();
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO platform."HelpdeskChatDrafts" ("Id","ChatId","IsVerification","ExpiresAtUtc")
            VALUES ({id},gen_random_uuid(),TRUE,CURRENT_TIMESTAMP);
            """, ct);
        await RejectAsync();
        Assert.Equal(1, await db.Database.ExecuteSqlAsync($"DELETE FROM platform.\"HelpdeskChatDrafts\" WHERE \"Id\"={id}", ct));

        await migrator.MigrateAsync(next, ct);
        var tenant = Guid.NewGuid();
        await using (var transaction = await db.Database.BeginTransactionAsync(ct))
        {
            await db.Database.ExecuteSqlAsync($"""
                INSERT INTO platform."Tenants" ("Id","Name","Kind","Status","RegistrationSource")
                VALUES ({tenant},'Prueba S7','Business','Active','SelfService');
                SELECT set_config('app.tenant_id', {tenant.ToString()}, true);
                INSERT INTO tenant."HelpdeskRequests" ("TenantId","Id","AuthorId","AuthorPeriodId","Origin","Type",
                    "Title","Description","Visibility","Status","CreatedAtUtc","StatusChangedAtUtc","LastChangedAtUtc",
                    "DeliveryState","Attempts","Revision")
                VALUES ({tenant},{id},gen_random_uuid(),gen_random_uuid(),'WhatsApp','Problem',
                    'Ejemplo','Consulta de prueba','Private','Received',CURRENT_TIMESTAMP,CURRENT_TIMESTAMP,CURRENT_TIMESTAMP,'Pending',0,1);
                """, ct);
            await transaction.CommitAsync(ct);
        }
        await RejectAsync();
        Assert.True(await db.Database.SqlQuery<bool>($"""
            SELECT relforcerowsecurity AS "Value" FROM pg_class WHERE oid='tenant."HelpdeskRequests"'::regclass
            """).SingleAsync(ct));

        async Task RejectAsync()
        {
            var error = await Assert.ThrowsAsync<PostgresException>(() => migrator.MigrateAsync(previous, ct));
            Assert.Equal(PostgresErrorCodes.RaiseException, error.SqlState);
            Assert.Contains("Cannot remove helpdesk chat data", error.MessageText);
        }
    }
}

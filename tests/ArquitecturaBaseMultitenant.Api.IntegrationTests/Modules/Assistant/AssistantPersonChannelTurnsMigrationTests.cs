using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;

/// <summary>Volver atrás no convierte una pregunta de WhatsApp en una de la app.</summary>
public sealed class AssistantPersonChannelTurnsMigrationTests
{
    [Fact]
    public async Task Upgrade_is_reversible_until_a_person_asks_through_a_channel()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var isolated = ApiFactory.ForSchemaMigration();
        await isolated.InitializeAsync();
        await using var db = new DesignTimeApplicationDbContextFactory().CreateDbContext([]);
        db.Database.SetConnectionString(isolated.AdminConnectionString);
        var migrator = db.GetService<IMigrator>();
        var migrations = db.Database.GetMigrations().ToArray();
        var index = Array.FindIndex(migrations, name => name.EndsWith("_AssistantPersonChannelTurns", StringComparison.Ordinal));
        Assert.True(index > 0);
        await migrator.MigrateAsync(migrations[index - 1], ct);
        Assert.Equal(0, await ColumnsAsync());
        await migrator.MigrateAsync(migrations[index], ct);
        Assert.Equal(2, await ColumnsAsync());

        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO platform."AssistantTurnWorks" ("Id","OwnerUserId","Access","ScopeTenantId","TenantKind","Culture","TimeZoneId","SessionStartedAtUtc",
                "ModelId","ProviderModelId","Effort","Funding","Status","StopRequested","CallStarted","CallSequence","CreatedAtUtc","DeadlineAtUtc","Channel")
            VALUES (gen_random_uuid(),gen_random_uuid(),'Business',gen_random_uuid(),'Business','es-AR','UTC',now(),
                gen_random_uuid(),'isolated','Low','Platform','Pending',false,false,0,now(),now(),'WhatsApp')
            """, ct);
        var error = await Assert.ThrowsAsync<PostgresException>(() => migrator.MigrateAsync(migrations[index - 1], ct));
        Assert.Equal(PostgresErrorCodes.RaiseException, error.SqlState);
        Assert.Equal(2, await ColumnsAsync());

        Task<int> ColumnsAsync() => db.Database.SqlQuery<int>($"""
            SELECT count(*)::int AS "Value" FROM information_schema.columns
            WHERE (table_schema, table_name, column_name) IN (('platform','AssistantTurnWorks','Channel'),('tenant','AssistantTurns','ChannelReads'))
            """).SingleAsync(ct);
    }
}

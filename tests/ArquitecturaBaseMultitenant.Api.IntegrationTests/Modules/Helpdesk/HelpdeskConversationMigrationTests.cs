using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Domain.Settings;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;

/// <summary>El cambio es reversible en vacío. La conexión técnica permanece aunque todavía no haya pedidos.</summary>
public sealed class HelpdeskConversationMigrationTests
{
    [Fact]
    public async Task Conversation_upgrade_validates_the_window_and_cannot_lose_a_platform_connection()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var isolated = ApiFactory.ForSchemaMigration();
        await isolated.InitializeAsync();
        await using var db = new DesignTimeApplicationDbContextFactory().CreateDbContext([]);
        db.Database.SetConnectionString(isolated.AdminConnectionString);
        var migrator = db.GetService<IMigrator>();
        var migrations = db.Database.GetMigrations().ToArray();
        var index = Array.FindIndex(migrations, name => name.EndsWith("_HelpdeskConversationAndPlatformJira", StringComparison.Ordinal));
        Assert.True(index > 0);
        Assert.EndsWith("_ValidateHelpdeskConfirmationDays", migrations[index + 1]);
        await migrator.MigrateAsync(migrations[index - 1], ct);
        await migrator.MigrateAsync(migrations[index], ct);
        var valid = db.Database.SqlQuery<bool>($"""SELECT convalidated AS "Value" FROM pg_constraint WHERE conrelid = 'platform."HelpdeskSettings"'::regclass AND conname = 'CK_HelpdeskSettings_ConfirmationDays'""");
        Assert.False(await valid.SingleAsync(ct));
        await migrator.MigrateAsync(migrations[index + 1], ct);
        Assert.True(await valid.SingleAsync(ct));
        Assert.Equal(2, await db.Database.SqlQuery<int>($"""SELECT count(*)::int AS "Value" FROM pg_class WHERE relnamespace='tenant'::regnamespace AND relname IN ('HelpdeskMessages','HelpdeskFacts') AND relrowsecurity AND relforcerowsecurity""").SingleAsync(ct));
        Assert.True(await db.Database.SqlQuery<bool>($"""
            SELECT bool_and(has_table_privilege('mt_app', name, privilege)) AS "Value"
            FROM unnest(ARRAY['tenant."HelpdeskFacts"', 'tenant."HelpdeskMessages"', 'platform."JiraConnections"']) t(name)
            CROSS JOIN unnest(ARRAY['SELECT','INSERT','UPDATE']) p(privilege)
            """).SingleAsync(ct));
        var id = PlatformJiraConnection.SingletonId;
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO platform."JiraConnections"
            ("Id","Site","AccountEmail","AccountId","ProtectedKey","LastTestedAtUtc","LastTestSucceeded","ChangedBy","ChangedAtUtc","CreatedAtUtc")
            VALUES ({id},'https://example.invalid','technical@example.invalid','technical','simulated',now(),true,{Guid.NewGuid()},now(),now())
            """, ct);
        var error = await Assert.ThrowsAsync<PostgresException>(() => migrator.MigrateAsync(migrations[index - 1], ct));
        Assert.Equal(PostgresErrorCodes.RaiseException, error.SqlState);
        Assert.Equal("Cannot remove support conversations or the platform Jira connection", error.MessageText);
        Assert.Contains(migrations[index], await db.Database.GetAppliedMigrationsAsync(ct));
        Assert.True(await db.Set<PlatformJiraConnection>().AnyAsync(x => x.Id == id, ct));
    }
}

using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;

/// <summary>La ruta nace apagada y la reversión se niega a quitarla una vez activada, incluso sin pedidos.</summary>
public sealed class HelpdeskRouteMigrationTests
{
    [Fact]
    public async Task Down_removes_an_idle_route_but_preserves_an_active_one_even_without_requests()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var isolated = ApiFactory.ForSchemaMigration();
        await isolated.InitializeAsync();
        await using var db = new DesignTimeApplicationDbContextFactory().CreateDbContext([]);
        db.Database.SetConnectionString(isolated.AdminConnectionString);
        var migrator = db.GetService<IMigrator>();
        var migrations = db.Database.GetMigrations().ToArray();
        var index = Array.FindIndex(migrations, name => name.EndsWith("_HelpdeskRequests", StringComparison.Ordinal));
        Assert.True(index > 0);

        await migrator.MigrateAsync(migrations[index - 1], ct);
        var route = db.Database.SqlQuery<bool>($"""SELECT rabbit AS "Value" FROM dispatch.routes WHERE family='helpdesk'""");
        Assert.False(await route.AnyAsync(ct));
        await migrator.MigrateAsync(migrations[index], ct);
        Assert.False(await route.SingleAsync(ct));

        await db.Database.ExecuteSqlAsync($"""INSERT INTO dispatch.dispatch_owner(origin) VALUES ('local') ON CONFLICT DO NOTHING""", ct);
        Assert.Equal(1, await db.Database.ExecuteSqlAsync($"""
            UPDATE dispatch.routes SET generation=generation+1, rabbit=true, origin='local' WHERE family='helpdesk'
            """, ct));
        var refused = await Assert.ThrowsAsync<PostgresException>(() => migrator.MigrateAsync(migrations[index - 1], ct));
        Assert.Equal(PostgresErrorCodes.RaiseException, refused.SqlState);
        Assert.Equal("Cannot remove an active support route or lose its work", refused.MessageText);
        Assert.Contains(migrations[index], await db.Database.GetAppliedMigrationsAsync(ct));
        Assert.True(await route.SingleAsync(ct));
    }
}

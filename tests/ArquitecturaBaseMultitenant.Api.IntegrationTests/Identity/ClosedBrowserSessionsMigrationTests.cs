using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Identity;

public sealed class ClosedBrowserSessionsMigrationTests
{
    [Fact]
    public async Task Down_removes_an_empty_table_but_preserves_a_recorded_logout_and_its_migration()
    {
        const string previous = "20261219072333_FormCatalogCapture";
        const string current = "20261219200517_ClosedBrowserSessions";
        var ct = TestContext.Current.CancellationToken;
        await using var isolated = ApiFactory.ForMigrationBeforeBankEntities(backgroundJobs: false);
        await isolated.InitializeAsync();
        await using var scope = isolated.Services.CreateAsyncScope();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(isolated.AdminConnectionString);
        options.UseOpenIddict<Guid>();
        await using var db = new ApplicationDbContext(options.Options, scope.ServiceProvider.GetRequiredService<ITenantContext>());
        var migrator = db.GetService<IMigrator>();

        await migrator.MigrateAsync(current, ct);
        await migrator.MigrateAsync(previous, ct);
        Assert.DoesNotContain(current, await db.Database.GetAppliedMigrationsAsync(ct));
        Assert.True(await db.Database.SqlQuery<bool>($"""
            SELECT to_regclass('identity."ClosedBrowserSessions"') IS NULL AS "Value"
            """).SingleAsync(ct));

        await migrator.MigrateAsync(current, ct);
        var id = Guid.CreateVersion7();
        var closedAtUtc = new DateTime(2026, 12, 19, 20, 0, 0, DateTimeKind.Utc);
        var keepUntilUtc = closedAtUtc.AddDays(91);
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO identity."ClosedBrowserSessions" ("Id", "SessionIdHash", "ClosedAtUtc", "KeepUntilUtc")
            VALUES ({id}, 'session-hash', {closedAtUtc}, {keepUntilUtc})
            """, ct);

        var refused = await Assert.ThrowsAsync<PostgresException>(() => migrator.MigrateAsync(previous, ct));
        Assert.Equal(PostgresErrorCodes.RaiseException, refused.SqlState);
        Assert.Contains(current, await db.Database.GetAppliedMigrationsAsync(ct));
        var preserved = await db.ClosedBrowserSessions.AsNoTracking().SingleAsync(ct);
        Assert.Equal(id, preserved.Id);
        Assert.Equal("session-hash", preserved.SessionIdHash);
        Assert.Equal(closedAtUtc, preserved.ClosedAtUtc);
        Assert.Equal(keepUntilUtc, preserved.KeepUntilUtc);
    }
}

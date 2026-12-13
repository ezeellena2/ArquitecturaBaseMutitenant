using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Seed;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Platform;

[Collection(ApiTestGroup.Name)]
public sealed class PlatformOutboxValidityMigrationTests
{
    [Fact]
    public async Task Upgrade_sets_defaults_and_down_refuses_to_lose_configured_values()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = ApiFactory.ForMigrationBeforeBankEntities();
        await factory.InitializeAsync();
        await factory.Services.SeedDatabaseAsync(ct);

        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(factory.AdminConnectionString);
        options.UseOpenIddict<Guid>();
        await using var db = new ApplicationDbContext(options.Options, new TenantContext());
        var migrations = db.Database.GetMigrations().ToArray();
        var current = Assert.Single(migrations, name => name.EndsWith("_PlatformOutboxValidity", StringComparison.Ordinal));
        var previous = migrations[Array.IndexOf(migrations, current) - 1];
        var migrator = db.GetService<IMigrator>();

        await migrator.MigrateAsync(previous, ct);
        Assert.DoesNotContain(current, await db.Database.GetAppliedMigrationsAsync(ct));
        await migrator.MigrateAsync(current, ct);
        Assert.Equal(new[] { 15, 24, 24, 24, 72 }, await ReadPeriodsAsync());
        await migrator.MigrateAsync(previous, ct);
        await migrator.MigrateAsync(current, ct);
        Assert.Equal(new[] { 15, 24, 24, 24, 72 }, await ReadPeriodsAsync());

        await db.Database.ExecuteSqlInterpolatedAsync($"""UPDATE platform."PlatformSettings" SET "OutboxBroadcastsHours" = {12};""", ct);
        // Un UPDATE de la versión anterior no nombra las columnas nuevas.
        await db.Database.ExecuteSqlInterpolatedAsync($"""UPDATE platform."PlatformSettings" SET "MaxOwnedOrganizations" = {4};""", ct);
        var refused = await Assert.ThrowsAsync<PostgresException>(() => migrator.MigrateAsync(previous, ct));
        Assert.Equal(PostgresErrorCodes.RaiseException, refused.SqlState);
        Assert.Equal("The previous schema cannot preserve the configured outbox validity periods.", refused.MessageText);
        Assert.Contains(current, await db.Database.GetAppliedMigrationsAsync(ct));
        Assert.Equal(new[] { 15, 24, 12, 24, 72 }, await ReadPeriodsAsync());

        Task<int[]> ReadPeriodsAsync() => db.PlatformSettings.AsNoTracking().Select(settings => new[]
        {
            settings.OutboxBotAutoReplyMinutes, settings.OutboxChatAndTemplatesHours, settings.OutboxBroadcastsHours,
            settings.OutboxAccountNoticesAndAlertsHours, settings.OutboxMandatoryLegalNoticesHours,
        }).SingleAsync(ct);
    }
}

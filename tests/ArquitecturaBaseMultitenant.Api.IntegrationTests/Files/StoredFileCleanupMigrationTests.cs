using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Files;

public sealed class StoredFileCleanupMigrationTests
{
    [Fact]
    public async Task Discovery_can_be_reverted_without_losing_released_rows_or_exposing_their_data()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var isolated = new ApiFactory { ManualDispatch = true };
        await isolated.InitializeAsync();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(isolated.AdminConnectionString);
        options.UseOpenIddict<Guid>();
        await using var db = new ApplicationDbContext(options.Options, new TenantContext());
        var migrator = db.GetService<IMigrator>();
        var migrations = db.Database.GetMigrations().ToArray();
        var index = Array.FindIndex(migrations, name => name.EndsWith("_StoredFileCleanupDiscovery", StringComparison.Ordinal));
        Assert.True(index > 0);
        var previous = migrations[index - 1];
        var current = migrations[index];

        var owner = Guid.CreateVersion7();
        var recent = Guid.CreateVersion7();
        var nowUtc = new DateTime(2026, 12, 9, 18, 0, 0, DateTimeKind.Utc);
        await migrator.MigrateAsync(previous, ct);
        await AddAsync(db, owner, nowUtc.AddHours(-2), "Suspended", ct);
        await AddAsync(db, recent, nowUtc.AddMinutes(-15), "Active", ct);

        await using var runtime = await RuntimeRoleConnection.OpenAsync(isolated.RuntimeConnectionString, null, ct);
        var cutoffUtc = nowUtc.AddHours(-1);
        var absent = await Assert.ThrowsAsync<PostgresException>(() => DiscoverAsync(runtime, cutoffUtc, ct));
        Assert.Equal(PostgresErrorCodes.UndefinedFunction, absent.SqlState);

        await migrator.MigrateAsync(current, ct);
        Assert.Equal([owner], await DiscoverAsync(runtime, cutoffUtc, ct));
        await using var direct = new NpgsqlCommand("""SELECT count(*) FROM tenant."StoredFiles";""", runtime);
        Assert.Equal(0L, await direct.ExecuteScalarAsync(ct));

        await migrator.MigrateAsync(previous, ct);
        var reverted = await Assert.ThrowsAsync<PostgresException>(() => DiscoverAsync(runtime, cutoffUtc, ct));
        Assert.Equal(PostgresErrorCodes.UndefinedFunction, reverted.SqlState);
        await using var inScope = await RuntimeRoleConnection.OpenAsync(isolated.RuntimeConnectionString, owner, ct);
        await using var privateRead = new NpgsqlCommand("""SELECT "ReleasedAtUtc" FROM tenant."StoredFiles";""", inScope);
        Assert.Equal(nowUtc.AddHours(-2), await privateRead.ExecuteScalarAsync(ct));

        await migrator.MigrateAsync(cancellationToken: ct);
        Assert.Equal([owner], await DiscoverAsync(runtime, cutoffUtc, ct));
        Assert.False(db.Database.HasPendingModelChanges());
    }

    private static async Task AddAsync(ApplicationDbContext db, Guid owner, DateTime releasedAtUtc, string status, CancellationToken ct)
    {
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO platform."Tenants" ("Id", "Name", "Kind", "Status", "RegistrationSource")
            VALUES ({owner}, 'B9 migration test', 'Business', {status}, 'Platform');
            """, ct);
        // La política RLS exige el alcance del dueño incluso en una migración, también si está suspendido.
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.tenant_id', {owner.ToString()}, true);", ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO tenant."StoredFiles"
                ("TenantId", "Id", "Use", "StorageKey", "FileName", "MediaType", "ByteLength", "Sha256", "CreatedAtUtc", "ReleasedAtUtc")
            VALUES ({owner}, {Guid.CreateVersion7()}, 'forms:record', {Guid.NewGuid().ToString("N")}, {new byte[] { 0 }},
                'application/pdf', 1, {new string('a', 64)}, {releasedAtUtc.AddHours(-1)}, {releasedAtUtc});
            """, ct);
        await transaction.CommitAsync(ct);
    }

    private static async Task<Guid[]> DiscoverAsync(NpgsqlConnection runtime, DateTime cutoffUtc, CancellationToken ct)
    {
        await using var query = new NpgsqlCommand("SELECT platform.find_organizations_with_released_files(@cutoffUtc)", runtime);
        query.Parameters.AddWithValue("cutoffUtc", cutoffUtc);
        await using var reader = await query.ExecuteReaderAsync(ct);
        var discovered = new List<Guid>();
        while (await reader.ReadAsync(ct)) discovered.Add(reader.GetGuid(0));
        return discovered.ToArray();
    }
}

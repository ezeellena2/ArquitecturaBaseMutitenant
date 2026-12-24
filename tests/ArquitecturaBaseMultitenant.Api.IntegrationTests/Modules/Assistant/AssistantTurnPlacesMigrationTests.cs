using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;

/// <summary>
/// KAN-708: el Down de <c>AssistantTurnPlaces</c> se niega con una consulta que espera su lugar o con un tope que Plataforma
/// cambió, porque la versión anterior no los ve, y deja la base como estaba; sin ninguno, vuelve atrás y la base sube otra vez.
/// </summary>
public sealed class AssistantTurnPlacesMigrationTests
{
    [Fact]
    public async Task Down_refuses_a_waiting_turn_or_a_changed_limit_and_goes_back_without_them()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var isolated = ApiFactory.ForMigrationBeforeBankEntities(backgroundJobs: false);
        await isolated.InitializeAsync();
        var nowUtc = isolated.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var turnId = (await AssistantTurnPlacesTests.SeedAsync(isolated, Guid.NewGuid(), 1, AssistantKeyFunding.OwnKey, nowUtc))[0];
        await AssistantTurnPlacesTests.LimitAsync(isolated, perOrganization: 10, platformKey: 50);
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(isolated.AdminConnectionString);
        options.UseOpenIddict<Guid>();
        await using var db = new ApplicationDbContext(options.Options, new NoTenant());
        var migrations = db.Database.GetMigrations().ToArray();
        var index = Array.FindIndex(migrations, name => name.EndsWith("_AssistantTurnPlaces", StringComparison.Ordinal));
        var migrator = db.GetService<IMigrator>();

        await RunAsync("""UPDATE platform."AssistantTurnWorks" SET "QueuedAtUtc" = now() WHERE "Id" = @turn""");
        await AssertRefusedAsync();
        await RunAsync("""UPDATE platform."AssistantTurnWorks" SET "QueuedAtUtc" = NULL WHERE "Id" = @turn""");
        await AssistantTurnPlacesTests.LimitAsync(isolated, perOrganization: 3, platformKey: 50);
        await AssertRefusedAsync();

        await AssistantTurnPlacesTests.LimitAsync(isolated, perOrganization: 10, platformKey: 50);
        await migrator.MigrateAsync(migrations[index - 1], ct);
        Assert.DoesNotContain(migrations[index], await db.Database.GetAppliedMigrationsAsync(ct));
        await migrator.MigrateAsync(cancellationToken: ct);
        Assert.False(db.Database.HasPendingModelChanges());

        async Task AssertRefusedAsync()
        {
            var refused = await Assert.ThrowsAsync<PostgresException>(() => migrator.MigrateAsync(migrations[index - 1], ct));
            Assert.Equal(PostgresErrorCodes.RaiseException, refused.SqlState);
            Assert.Contains(migrations[index], await db.Database.GetAppliedMigrationsAsync(ct));
            Assert.Equal(2L, await ColumnsAsync());
            // Las migraciones posteriores sí volvieron atrás: se suben otra vez para seguir con el modelo actual.
            await migrator.MigrateAsync(cancellationToken: ct);
        }

        // Las columnas de la migración siguen: la guarda se niega con las tablas bloqueadas, antes de borrarlas.
        async Task<long> ColumnsAsync()
        {
            await using var connection = new NpgsqlConnection(isolated.AdminConnectionString);
            await connection.OpenAsync(ct);
            await using var command = new NpgsqlCommand("""
                SELECT count(*) FROM information_schema.columns WHERE table_schema = 'platform'
                  AND column_name IN ('QueuedAtUtc', 'MaxConcurrentTurnsPerOrganization')
                """, connection);
            return (long)(await command.ExecuteScalarAsync(ct))!;
        }

        async Task RunAsync(string sql)
        {
            await using var connection = new NpgsqlConnection(isolated.AdminConnectionString);
            await connection.OpenAsync(ct);
            await using var command = new NpgsqlCommand(sql, connection);
            command.Parameters.AddWithValue("turn", turnId);
            Assert.Equal(1, await command.ExecuteNonQueryAsync(ct));
        }
    }

    private sealed class NoTenant : ITenantContext
    {
        public Guid? TenantId => null;
        public TenantKind? TenantKind => null;
        public Guid RequiredTenantId => throw new InvalidOperationException("No tenant.");
    }
}

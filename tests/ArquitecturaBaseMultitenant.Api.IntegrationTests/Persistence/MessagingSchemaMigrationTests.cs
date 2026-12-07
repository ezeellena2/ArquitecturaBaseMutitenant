using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Persistence;

/// <summary>
/// La migración del esquema <c>messaging</c> de Wolverine (B5, ADR 0076 §2) va y vuelve: el Up crea el esquema con sus
/// permisos para <c>mt_app</c> y el vencimiento de la cola de muertos; el Down sin sobres lo borra y deja volver a correr el
/// Up, y con un sobre pendiente o muerto se niega antes de borrar nada.
/// </summary>
public sealed class MessagingSchemaMigrationTests
{
    private const string Previous = "20261207022915_FormLifecycleDeprecationIndex";
    private const string Current = "20261207185900_MessagingSchema";

    [Fact]
    public async Task Down_goes_back_without_envelopes_and_refuses_to_lose_one()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var isolated = new ApiFactory();
        await isolated.InitializeAsync();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(isolated.AdminConnectionString);
        options.UseOpenIddict<Guid>();
        await using var db = new ApplicationDbContext(options.Options, new NoTenant());
        var migrator = db.GetService<IMigrator>();

        await migrator.MigrateAsync(Previous, ct);
        Assert.False(await ScalarAsync<bool>("SELECT EXISTS (SELECT 1 FROM pg_namespace WHERE nspname = 'messaging')"));

        await migrator.MigrateAsync(Current, ct);
        Assert.True(await ScalarAsync<bool>("SELECT to_regclass('messaging.wolverine_queue_work') IS NOT NULL"));
        Assert.True(await ScalarAsync<bool>("""
            SELECT EXISTS (SELECT 1 FROM information_schema.columns
                WHERE table_schema = 'messaging' AND table_name = 'wolverine_dead_letters' AND column_name = 'expires')
            """));
        bool[] expectedGrants = [true, true, true, true, false];
        var grants = await ScalarAsync<bool[]>("""
            SELECT ARRAY[has_table_privilege('mt_app', 'messaging.wolverine_dead_letters', 'SELECT'),
                has_table_privilege('mt_app', 'messaging.wolverine_dead_letters', 'INSERT'),
                has_table_privilege('mt_app', 'messaging.wolverine_dead_letters', 'UPDATE'),
                has_table_privilege('mt_app', 'messaging.wolverine_dead_letters', 'DELETE'),
                has_table_privilege('mt_app', 'messaging.wolverine_dead_letters', 'TRUNCATE')]
            """);
        Assert.Equal(expectedGrants, grants);

        var deadLetterId = Guid.CreateVersion7();
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO messaging.wolverine_dead_letters (id, body, message_type) VALUES ({deadLetterId}, {new byte[] { 1 }}, 'test.pendiente')
            """, ct);

        var refused = await Assert.ThrowsAsync<PostgresException>(() => migrator.MigrateAsync(Previous, ct));
        Assert.Equal(PostgresErrorCodes.RaiseException, refused.SqlState);
        Assert.Equal(1, await ScalarAsync<int>("SELECT count(*)::int FROM messaging.wolverine_dead_letters"));
        Assert.Contains(Current, await db.Database.GetAppliedMigrationsAsync(ct));
        Assert.False(db.Database.HasPendingModelChanges());

        async Task<T> ScalarAsync<T>(string sql)
        {
            await using var connection = new NpgsqlConnection(isolated.AdminConnectionString);
            await connection.OpenAsync(ct);
            await using var command = new NpgsqlCommand(sql, connection);
            return (T)(await command.ExecuteScalarAsync(ct))!;
        }
    }

    private sealed class NoTenant : ITenantContext
    {
        public Guid? TenantId => null;
        public TenantKind? TenantKind => null;
        public Guid RequiredTenantId => throw new InvalidOperationException("No tenant.");
    }
}

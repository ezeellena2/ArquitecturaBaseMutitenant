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
public sealed partial class MessagingSchemaMigrationTests
{
    private const string Previous = "20261207022915_FormLifecycleDeprecationIndex";
    private const string Current = "20261207185900_MessagingSchema";
    private const string Dedicated = "20261208035600_DedicatedQueues";

    [Fact]
    public async Task Down_goes_back_without_envelopes_and_refuses_to_lose_one()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var isolated = new ApiFactory { ManualDispatch = true };
        await isolated.InitializeAsync();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(isolated.AdminConnectionString);
        options.UseOpenIddict<Guid>();
        await using var db = new ApplicationDbContext(options.Options, new NoTenant());
        var migrator = db.GetService<IMigrator>();

        await migrator.MigrateAsync(Previous, ct);
        Assert.False(await ScalarAsync<bool>("SELECT EXISTS (SELECT 1 FROM pg_namespace WHERE nspname = 'messaging')"));

        await migrator.MigrateAsync(Current, ct);
        Assert.True(await ScalarAsync<bool>("SELECT to_regclass('messaging.wolverine_queue_work') IS NOT NULL"));
        Assert.False(await ScalarAsync<bool>("SELECT to_regclass('messaging.wolverine_queue_assistant') IS NOT NULL"));
        Assert.False(await ScalarAsync<bool>("SELECT to_regclass('messaging.wolverine_queue_forms') IS NOT NULL"));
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

        await migrator.MigrateAsync(Dedicated, ct);
        foreach (var table in new[]
        {
            "messaging.wolverine_queue_assistant",
            "messaging.wolverine_queue_assistant_scheduled",
            "messaging.wolverine_queue_forms",
            "messaging.wolverine_queue_forms_scheduled",
        })
        {
            Assert.True(await ScalarAsync<bool>($"SELECT to_regclass('{table}') IS NOT NULL"), table);
            var dedicatedGrants = await ScalarAsync<bool[]>($"""
                SELECT ARRAY[has_table_privilege('mt_app', '{table}', 'SELECT'),
                    has_table_privilege('mt_app', '{table}', 'INSERT'),
                    has_table_privilege('mt_app', '{table}', 'UPDATE'),
                    has_table_privilege('mt_app', '{table}', 'DELETE'),
                    has_table_privilege('mt_app', '{table}', 'TRUNCATE')]
                """);
            Assert.Equal(expectedGrants, dedicatedGrants);
        }

        // Sin sobres en las colas dedicadas, Down vuelve limpio a MessagingSchema y Up recrea las cuatro tablas.
        await migrator.MigrateAsync(Current, ct);
        Assert.False(await ScalarAsync<bool>("SELECT to_regclass('messaging.wolverine_queue_assistant') IS NOT NULL"));
        Assert.False(await ScalarAsync<bool>("SELECT to_regclass('messaging.wolverine_queue_forms') IS NOT NULL"));
        Assert.True(await ScalarAsync<bool>("SELECT to_regclass('messaging.wolverine_queue_work') IS NOT NULL"));

        await migrator.MigrateAsync(Dedicated, ct);
        var scheduledId = Guid.CreateVersion7();
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO messaging.wolverine_queue_forms_scheduled (id, body, message_type, execution_time)
            VALUES ({scheduledId}, {new byte[] { 1 }}, 'forms.execute-publication', now() + interval '5 minutes')
            """, ct);

        var dedicatedRefused = await Assert.ThrowsAsync<PostgresException>(() => migrator.MigrateAsync(Current, ct));
        Assert.Equal(PostgresErrorCodes.RaiseException, dedicatedRefused.SqlState);
        Assert.Equal(1, await ScalarAsync<int>("SELECT count(*)::int FROM messaging.wolverine_queue_forms_scheduled"));
        Assert.Contains(Dedicated, await db.Database.GetAppliedMigrationsAsync(ct));

        await db.Database.ExecuteSqlAsync($"DELETE FROM messaging.wolverine_queue_forms_scheduled WHERE id = {scheduledId}", ct);
        await migrator.MigrateAsync(Current, ct);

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

    [Fact]
    public async Task WhatsApp_attachment_migration_goes_back_only_when_the_dedicated_queue_is_empty()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var isolated = new ApiFactory { ManualDispatch = true };
        await isolated.InitializeAsync();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(isolated.AdminConnectionString);
        options.UseOpenIddict<Guid>();
        await using var db = new ApplicationDbContext(options.Options, new NoTenant());
        var migrator = db.GetService<IMigrator>();
        var migrations = db.GetService<IMigrationsAssembly>().Migrations.Keys.ToList();
        var current = Assert.Single(migrations, migration => migration.EndsWith("_WhatsAppChatFiles", StringComparison.Ordinal));
        var previous = migrations[migrations.IndexOf(current) - 1];

        await migrator.MigrateAsync(current, ct);
        var envelopeId = Guid.CreateVersion7();
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO messaging.wolverine_queue_whatsapp_scheduled (id, body, message_type, execution_time)
            VALUES ({envelopeId}, {new byte[] { 1 }}, 'whatsapp.download-chat-media', now() + interval '1 hour')
            """, ct);
        var refused = await Assert.ThrowsAsync<PostgresException>(() => migrator.MigrateAsync(previous, ct));
        Assert.Equal(PostgresErrorCodes.RaiseException, refused.SqlState);
        Assert.Contains(current, await db.Database.GetAppliedMigrationsAsync(ct));
        Assert.True(await HasScheduledQueueAsync());

        Assert.Equal(1, await db.Database.ExecuteSqlAsync($"DELETE FROM messaging.wolverine_queue_whatsapp_scheduled WHERE id = {envelopeId}", ct));
        await migrator.MigrateAsync(previous, ct);
        Assert.False(await HasScheduledQueueAsync());
        await migrator.MigrateAsync(current, ct);
        Assert.True(await HasScheduledQueueAsync());

        Task<bool> HasScheduledQueueAsync() => db.Database.SqlQuery<bool>($"""
            SELECT to_regclass('messaging.wolverine_queue_whatsapp_scheduled') IS NOT NULL AS "Value"
            """).SingleAsync(ct);
    }

    private sealed class NoTenant : ITenantContext
    {
        public Guid? TenantId => null;
        public TenantKind? TenantKind => null;
        public Guid RequiredTenantId => throw new InvalidOperationException("No tenant.");
    }
}

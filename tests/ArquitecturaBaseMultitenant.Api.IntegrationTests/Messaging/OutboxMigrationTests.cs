using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Messaging;

/// <summary>Upgrade de datos históricos: limpiar solo terminales conserva los reintentos de todos los canales.</summary>
public sealed class OutboxMigrationTests
{
    [Fact]
    public async Task Upgrade_clears_terminal_payloads_and_preserves_pending_and_retryable_messages()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var isolated = new ApiFactory();
        await isolated.InitializeAsync();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(isolated.AdminConnectionString);
        options.UseOpenIddict<Guid>();
        await using var context = new ApplicationDbContext(options.Options, new TenantContext());
        var migrator = context.GetService<IMigrator>();
        await migrator.MigrateAsync("20261008184407_WhatsAppIdentity", ct);
        var nowUtc = TimeProvider.System.GetUtcNow().UtcDateTime;
        var expected = new Dictionary<Guid, bool>();
        foreach (var channel in new[] { "email", "whatsapp" })
            foreach (var (status, retryable) in new[] { ("Sent", false), ("Cancelled", false), ("Failed", false), ("Failed", true), ("Pending", true) })
            {
                var id = Guid.CreateVersion7(); expected.Add(id, retryable);
                DateTime? next = retryable ? nowUtc : null;
                await context.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO platform."OutboxMessages" ("Id", "Channel", "EncryptedPayload", "Status", "Attempts", "CreatedAtUtc", "NextAttemptAtUtc")
                    VALUES ({id}, {channel}, 'historic-cipher', {status}, 0, {nowUtc}, {next});
                    """, ct);
            }
        await migrator.MigrateAsync(cancellationToken: ct);
        foreach (var row in await context.OutboxMessages.AsNoTracking().Where(value => expected.Keys.Contains(value.Id)).ToArrayAsync(ct))
            Assert.Equal(expected[row.Id] ? "historic-cipher" : string.Empty, row.EncryptedPayload);
        Assert.False(context.Database.HasPendingModelChanges());
    }

    /// <summary>
    /// ADR 0066: el Up suma el orden, la prioridad y el plazo, y pasa a pendiente lo que esperaba un reintento; el Down vuelve
    /// sin filas «Sin confirmar» y, con alguna, se niega antes de borrar nada, porque la versión anterior no la puede leer.
    /// </summary>
    [Fact]
    public async Task Uncertain_and_ordering_go_up_and_down_and_refuse_to_lose_an_unconfirmed_send()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var isolated = new ApiFactory();
        await isolated.InitializeAsync();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(isolated.AdminConnectionString);
        options.UseOpenIddict<Guid>();
        await using var context = new ApplicationDbContext(options.Options, new TenantContext());
        var migrator = context.GetService<IMigrator>();
        const string previous = "20261124215753_MessageQuotaBuckets";
        const string current = "20261124235254_OutboxUncertainAndOrdering";
        await migrator.MigrateAsync(previous, ct);
        var nowUtc = TimeProvider.System.GetUtcNow().UtcDateTime;
        var retrying = Guid.CreateVersion7();
        var failed = Guid.CreateVersion7();
        await context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO platform."OutboxMessages" ("Id", "Channel", "EncryptedPayload", "Status", "Attempts", "CreatedAtUtc", "NextAttemptAtUtc")
            VALUES ({retrying}, 'email', 'cipher', 'Failed', 1, {nowUtc}, {nowUtc}), ({failed}, 'email', '', 'Failed', 5, {nowUtc}, NULL);
            """, ct);

        await migrator.MigrateAsync(current, ct);
        var rows = await context.OutboxMessages.AsNoTracking()
            .Where(value => value.Id == retrying || value.Id == failed)
            .Select(value => new { value.Id, value.Status, value.Priority, value.OrderingKey })
            .ToDictionaryAsync(value => value.Id, ct);
        Assert.Equal(OutboxStatus.Pending, rows[retrying].Status);
        Assert.Equal(OutboxStatus.Failed, rows[failed].Status);
        Assert.All(rows.Values, row => Assert.Equal(OutboxPriority.Notice, row.Priority));
        Assert.All(rows.Values, row => Assert.Null(row.OrderingKey));
        // Lo que inserta la versión anterior, sin la columna, queda como aviso.
        var legacy = Guid.CreateVersion7();
        await context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO platform."OutboxMessages" ("Id", "Channel", "EncryptedPayload", "Status", "Attempts", "CreatedAtUtc", "NextAttemptAtUtc")
            VALUES ({legacy}, 'email', 'cipher', 'Pending', 0, {nowUtc}, {nowUtc});
            """, ct);
        Assert.Equal(OutboxPriority.Notice, await context.OutboxMessages.AsNoTracking()
            .Where(value => value.Id == legacy)
            .Select(value => value.Priority)
            .SingleAsync(ct));

        var uncertain = Guid.CreateVersion7();
        await context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO platform."OutboxMessages" ("Id", "Channel", "EncryptedPayload", "Status", "Attempts", "CreatedAtUtc", "Priority")
            VALUES ({uncertain}, 'email', '', 'Uncertain', 1, {nowUtc}, 0);
            """, ct);
        var refused = await Assert.ThrowsAsync<PostgresException>(() => migrator.MigrateAsync(previous, ct));
        Assert.Equal(PostgresErrorCodes.RaiseException, refused.SqlState);
        Assert.Contains(current, await context.Database.GetAppliedMigrationsAsync(ct));

        await context.Database.ExecuteSqlInterpolatedAsync($"""DELETE FROM platform."OutboxMessages" WHERE "Id" = {uncertain}""", ct);
        await migrator.MigrateAsync(previous, ct);
        Assert.DoesNotContain(current, await context.Database.GetAppliedMigrationsAsync(ct));
        await migrator.MigrateAsync(current, ct);
        Assert.False(context.Database.HasPendingModelChanges());
    }

    private const string BeforeRotation = "20261128120500_OutboxFairnessTenantId";
    private const string RotationMigration = "20261128210643_OutboxRotationIndex";
    private const string BeforeDropDue = "20261201004121_RestrictRuntimeReferenceAndAuditPrivileges";
    private const string DropDueMigration = "20261201004837_DropOutboxDueAndNarrowOrderingIndex";
    private const string Rotation = "IX_OutboxMessages_Rotation";
    private const string Fairness = "IX_OutboxMessages_Fairness";
    private const string Due = "IX_OutboxMessages_Due";
    private const string Ordering = "IX_OutboxMessages_Ordering";

    /// <summary>
    /// KAN-113: el Up deja el índice de los turnos sin el historial (<c>NextAttemptAtUtc</c> nulo) y saca el de la equidad, que
    /// ninguna versión lee; <c>Due</c> se queda, porque la versión que convive con esta reserva en su orden (ADR 0060), y se borra
    /// en el despliegue siguiente. El Down los deja como estaban. Va con <c>CONCURRENTLY</c>, fuera de una transacción, por el
    /// migrador de EF como el bundle, y cada índice que queda es válido.
    /// </summary>
    [Fact]
    public async Task The_rotation_index_goes_up_and_down_concurrently_and_leaves_valid_indexes()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var isolated = new ApiFactory();
        await isolated.InitializeAsync();
        await using var context = AdminContext(isolated);
        var migrator = context.GetService<IMigrator>();

        await migrator.MigrateAsync(RotationMigration, ct);
        var up = await OutboxIndexesAsync(isolated, ct);
        Assert.Contains("\"NextAttemptAtUtc\" IS NOT NULL", up[Rotation], StringComparison.Ordinal);
        Assert.DoesNotContain(Fairness, up.Keys);
        Assert.Contains(Due, up.Keys);

        await migrator.MigrateAsync(BeforeRotation, ct);
        var down = await OutboxIndexesAsync(isolated, ct);
        Assert.DoesNotContain(Rotation, down.Keys);
        Assert.Contains(Fairness, down.Keys);
        Assert.Equal(up[Due], down[Due]);

        await migrator.MigrateAsync(RotationMigration, ct);
        Assert.Equal(up, await OutboxIndexesAsync(isolated, ct));

        await migrator.MigrateAsync(cancellationToken: ct);
        Assert.False(context.Database.HasPendingModelChanges());
    }

    /// <summary>
    /// KAN-185: el Up borra <c>IX_OutboxMessages_Due</c> y estrecha <c>IX_OutboxMessages_Ordering</c> con
    /// <c>NextAttemptAtUtc IS NOT NULL</c> fuera de transacción (<c>CONCURRENTLY</c>); el Down los restaura simétricamente.
    /// </summary>
    [Fact]
    public async Task Drops_due_and_narrows_ordering_index_concurrently_and_leaves_valid_indexes()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var isolated = new ApiFactory();
        await isolated.InitializeAsync();
        await using var context = AdminContext(isolated);
        var migrator = context.GetService<IMigrator>();

        var up = await OutboxIndexesAsync(isolated, ct);
        Assert.DoesNotContain(Due, up.Keys);
        Assert.Contains("\"NextAttemptAtUtc\" IS NOT NULL", up[Rotation], StringComparison.Ordinal);
        Assert.Contains("\"NextAttemptAtUtc\" IS NOT NULL", up[Ordering], StringComparison.Ordinal);

        await migrator.MigrateAsync(BeforeDropDue, ct);
        var down = await OutboxIndexesAsync(isolated, ct);
        Assert.Contains(Due, down.Keys);
        Assert.DoesNotContain("\"NextAttemptAtUtc\" IS NOT NULL", down[Due], StringComparison.Ordinal);
        Assert.DoesNotContain("\"NextAttemptAtUtc\" IS NOT NULL", down[Ordering], StringComparison.Ordinal);

        await migrator.MigrateAsync(cancellationToken: ct);
        Assert.Equal(up, await OutboxIndexesAsync(isolated, ct));
        Assert.False(context.Database.HasPendingModelChanges());
    }

    /// <summary>
    /// KAN-185: si la recreación de <c>IX_OutboxMessages_Ordering</c> se corta a mitad de <c>CONCURRENTLY</c> dejando un
    /// índice inválido sin anotar la migración, volver a correr el migrador suelta el inválido y deja el esquema limpio.
    /// </summary>
    [Fact]
    public async Task Drop_due_and_ordering_migration_recovers_after_a_cut_concurrently()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var isolated = new ApiFactory();
        await isolated.InitializeAsync();
        await using var context = AdminContext(isolated);
        var migrator = context.GetService<IMigrator>();
        var migrated = await OutboxIndexesAsync(isolated, ct);

        await migrator.MigrateAsync(BeforeDropDue, ct);
        await using (var superuser = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(isolated.BootstrapConnectionString) { Database = isolated.DatabaseName }.ConnectionString))
        {
            await superuser.OpenAsync(ct);
            await using var cut = new NpgsqlCommand($"""DROP INDEX IF EXISTS platform."{Due}"; UPDATE pg_index SET indisvalid = false WHERE indexrelid = 'platform."{Ordering}"'::regclass;""", superuser);
            await cut.ExecuteNonQueryAsync(ct);
        }

        Assert.False(await IsValidAsync(isolated, Ordering, ct));
        Assert.DoesNotContain(DropDueMigration, await context.Database.GetAppliedMigrationsAsync(ct));

        await migrator.MigrateAsync(cancellationToken: ct);
        Assert.Equal(migrated, await OutboxIndexesAsync(isolated, ct));
        Assert.Contains(DropDueMigration, await context.Database.GetAppliedMigrationsAsync(ct));
    }

    /// <summary>
    /// KAN-113: un <c>CONCURRENTLY</c> que se corta deja su índice inválido con su nombre y la migración sin anotar en el
    /// historial, al crear el de los turnos o al soltar el de la equidad con el nuevo ya creado. Volver a correr el Up termina
    /// igual que una base que migró de una vez, con cada índice válido.
    /// </summary>
    [Fact]
    public async Task The_rotation_index_migrates_again_after_a_cut_concurrently()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var isolated = new ApiFactory();
        await isolated.InitializeAsync();
        await using var context = AdminContext(isolated);
        var migrator = context.GetService<IMigrator>();
        var migrated = await OutboxIndexesAsync(isolated, ct);
        const string createRotation = """CREATE INDEX "IX_OutboxMessages_Rotation" ON platform."OutboxMessages" ("Priority", "TenantId", "NextAttemptAtUtc", "Id") WHERE "Status" IN ('Pending', 'Failed') AND "NextAttemptAtUtc" IS NOT NULL;""";

        foreach (var invalid in new[] { Rotation, Fairness })
        {
            await migrator.MigrateAsync(BeforeRotation, ct);
            // Como el corte: pg_index lo marca inválido, que solo puede tocar el superusuario.
            await using (var superuser = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(isolated.BootstrapConnectionString) { Database = isolated.DatabaseName }.ConnectionString))
            {
                await superuser.OpenAsync(ct);
                await using var cut = new NpgsqlCommand($"""{createRotation} UPDATE pg_index SET indisvalid = false WHERE indexrelid = 'platform."{invalid}"'::regclass;""", superuser);
                await cut.ExecuteNonQueryAsync(ct);
            }
            Assert.False(await IsValidAsync(isolated, invalid, ct));
            Assert.DoesNotContain(RotationMigration, await context.Database.GetAppliedMigrationsAsync(ct));

            await migrator.MigrateAsync(cancellationToken: ct);
            Assert.Equal(migrated, await OutboxIndexesAsync(isolated, ct));
            Assert.Contains(RotationMigration, await context.Database.GetAppliedMigrationsAsync(ct));
        }
    }

    private static ApplicationDbContext AdminContext(ApiFactory factory)
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(factory.AdminConnectionString);
        options.UseOpenIddict<Guid>();
        return new ApplicationDbContext(options.Options, new TenantContext());
    }

    private static async Task<bool> IsValidAsync(ApiFactory factory, string index, CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(factory.AdminConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new NpgsqlCommand("""
            SELECT entry.indisvalid FROM pg_index entry JOIN pg_class named ON named.oid = entry.indexrelid
            WHERE entry.indrelid = 'platform."OutboxMessages"'::regclass AND named.relname = @index
            """, connection);
        command.Parameters.AddWithValue("index", index);
        return (bool)(await command.ExecuteScalarAsync(ct))!;
    }

    /// <summary>Los índices de la cola, con su condición; uno inválido (un CONCURRENTLY que se cortó) hace fallar la prueba.</summary>
    private static async Task<Dictionary<string, string>> OutboxIndexesAsync(ApiFactory factory, CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(factory.AdminConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new NpgsqlCommand("""
            SELECT named.relname, entry.indisvalid, coalesce(pg_get_expr(entry.indpred, entry.indrelid), '')
            FROM pg_index entry JOIN pg_class named ON named.oid = entry.indexrelid
            WHERE entry.indrelid = 'platform."OutboxMessages"'::regclass
            """, connection);
        var indexes = new Dictionary<string, string>();
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            Assert.True(reader.GetBoolean(1), $"{reader.GetString(0)} quedó inválido.");
            indexes.Add(reader.GetString(0), reader.GetString(2));
        }
        return indexes;
    }
}

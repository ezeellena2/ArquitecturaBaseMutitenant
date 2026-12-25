using System.Data;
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
        await using var isolated = new ApiFactory { ManualDispatch = true };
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
        await using var isolated = new ApiFactory { ManualDispatch = true };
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
    private const string OrderingStillToGo = "IX_OutboxMessages_OrderingStillToGo";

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
        await using var isolated = new ApiFactory { ManualDispatch = true };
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
    /// KAN-185: el Up crea <c>IX_OutboxMessages_OrderingStillToGo</c>, el de lo anterior de un mismo destino sin el historial
    /// fallido (<c>NextAttemptAtUtc IS NOT NULL</c>), y recién después borra <c>IX_OutboxMessages_Ordering</c> y
    /// <c>IX_OutboxMessages_Due</c>, todo con <c>CONCURRENTLY</c>; el Down vuelve a crear los dos viejos y después suelta el nuevo.
    /// </summary>
    [Fact]
    public async Task Drops_due_and_replaces_ordering_with_a_narrower_index_concurrently_and_leaves_valid_indexes()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var isolated = new ApiFactory { ManualDispatch = true };
        await isolated.InitializeAsync();
        await using var context = AdminContext(isolated);
        var migrator = context.GetService<IMigrator>();

        var up = await OutboxIndexesAsync(isolated, ct);
        Assert.DoesNotContain(Due, up.Keys);
        Assert.DoesNotContain(Ordering, up.Keys);
        Assert.Contains("\"NextAttemptAtUtc\" IS NOT NULL", up[Rotation], StringComparison.Ordinal);
        Assert.Contains("\"NextAttemptAtUtc\" IS NOT NULL", up[OrderingStillToGo], StringComparison.Ordinal);

        await migrator.MigrateAsync(BeforeDropDue, ct);
        var down = await OutboxIndexesAsync(isolated, ct);
        Assert.DoesNotContain(OrderingStillToGo, down.Keys);
        Assert.DoesNotContain("\"NextAttemptAtUtc\" IS NOT NULL", down[Due], StringComparison.Ordinal);
        Assert.DoesNotContain("\"NextAttemptAtUtc\" IS NOT NULL", down[Ordering], StringComparison.Ordinal);

        await migrator.MigrateAsync(cancellationToken: ct);
        Assert.Equal(up, await OutboxIndexesAsync(isolated, ct));
        Assert.False(context.Database.HasPendingModelChanges());
    }

    /// <summary>
    /// KAN-185, el corte real: antes de marcar válido su índice, un <c>CREATE INDEX CONCURRENTLY</c> espera a cada transacción con
    /// una foto anterior de la base, y si en esa espera vence el tiempo, el índice queda inválido y la migración sin anotar. Como
    /// el nuevo va con otro nombre y antes de soltar los viejos (docs/guides/migracion.md, punto 3), durante el corte
    /// <c>IX_OutboxMessages_Ordering</c> sigue válido y la búsqueda de lo anterior de cada chat no se queda sin índice. Volver a
    /// correr el migrador suelta el inválido y termina igual que una base que migró de una vez.
    /// </summary>
    [Fact]
    public async Task A_cut_while_building_the_new_ordering_index_keeps_the_old_one_valid_and_migrates_again()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var isolated = new ApiFactory { ManualDispatch = true };
        await isolated.InitializeAsync();
        await using var context = AdminContext(isolated);
        var migrator = context.GetService<IMigrator>();
        var migrated = await OutboxIndexesAsync(isolated, ct);
        await migrator.MigrateAsync(BeforeDropDue, ct);

        await using (var reader = new NpgsqlConnection(isolated.AdminConnectionString))
        {
            await reader.OpenAsync(ct);
            // Una foto abierta (REPEATABLE READ) que no toma ningún bloqueo de la cola: el DROP INDEX CONCURRENTLY no la espera,
            // y el CREATE INDEX CONCURRENTLY sí, hasta que vence el statement_timeout de la conexión que migra.
            await using var older = await reader.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
            await using (var photo = new NpgsqlCommand("SELECT 1", reader, older)) await photo.ExecuteScalarAsync(ct);
            await using var cutContext = AdminContext(isolated, "-c statement_timeout=3000");
            var cut = await Assert.ThrowsAsync<PostgresException>(() => cutContext.GetService<IMigrator>().MigrateAsync(cancellationToken: ct));
            Assert.Equal(PostgresErrorCodes.QueryCanceled, cut.SqlState);
        }

        Assert.True(await IsValidAsync(isolated, Ordering, ct), $"{Ordering} quedó inválido o no está después del corte.");
        Assert.True(await IsValidAsync(isolated, Due, ct), $"{Due} quedó inválido o no está después del corte.");
        Assert.False(await IsValidAsync(isolated, OrderingStillToGo, ct), $"{OrderingStillToGo} no quedó inválido con el corte.");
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
        await using var isolated = new ApiFactory { ManualDispatch = true };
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

    /// <summary>
    /// ADR 0062: el Up suma la hora del cierre sin inventarla en lo que ya había terminado, y la purga y su índice pasan a contar
    /// desde ahí. El Down vuelve a la fecha y a los índices anteriores, también el de las bajas de cuenta vencidas.
    /// </summary>
    [Fact]
    public async Task The_closing_date_its_index_and_the_purge_function_go_up_and_down()
    {
        const string before = "20261224202053_AssistantOperationSettings";
        const string retention = "IX_OutboxMessages_Retention";
        const string closedRetention = "IX_OutboxMessages_ClosedRetention";
        var ct = TestContext.Current.CancellationToken;
        await using var isolated = new ApiFactory { ManualDispatch = true };
        await isolated.InitializeAsync();
        await using var context = AdminContext(isolated);
        var migrator = context.GetService<IMigrator>();
        var up = await OutboxIndexesAsync(isolated, ct);
        Assert.Contains(closedRetention, up.Keys);
        Assert.DoesNotContain(retention, up.Keys);
        Assert.Equal(["IX_AspNetUsers_DeletionDue"], await DeletionIndexesAsync());

        await migrator.MigrateAsync(before, ct);
        var down = await OutboxIndexesAsync(isolated, ct);
        Assert.Contains(retention, down.Keys);
        Assert.DoesNotContain(closedRetention, down.Keys);
        Assert.Equal(["IX_AspNetUsers_DeletionScheduledForUtc"], await DeletionIndexesAsync());
        // Lo cerró la versión anterior: se encoló hace 40 días y venció hace 5.
        var nowUtc = TimeProvider.System.GetUtcNow().UtcDateTime;
        var closed = Guid.CreateVersion7();
        await context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO platform."OutboxMessages" ("Id", "Channel", "EncryptedPayload", "Status", "Attempts", "CreatedAtUtc", "DiscardAfterUtc")
            VALUES ({closed}, 'email', '', 'Uncertain', 1, {nowUtc.AddDays(-40)}, {nowUtc.AddDays(-5)});
            """, ct);

        await migrator.MigrateAsync(cancellationToken: ct);
        Assert.Equal(up, await OutboxIndexesAsync(isolated, ct));
        Assert.Null(await context.OutboxMessages.AsNoTracking().Where(row => row.Id == closed).Select(row => row.ClosedAtUtc).SingleAsync(ct));
        Assert.Equal(0, await PurgeAsync());
        Assert.False(context.Database.HasPendingModelChanges());

        await migrator.MigrateAsync(before, ct);
        Assert.Equal(1, await PurgeAsync());
        await migrator.MigrateAsync(cancellationToken: ct);

        async Task<int> PurgeAsync() => await context.Database.SqlQuery<int>(
            $"""SELECT platform.purge_outbox_messages({new[] { closed }}, {nowUtc.AddDays(-30)}) AS "Value" """).SingleAsync(ct);

        async Task<string[]> DeletionIndexesAsync() => await context.Database.SqlQuery<string>($"""
            SELECT indexname::text AS "Value" FROM pg_indexes
            WHERE schemaname = 'identity' AND tablename = 'AspNetUsers' AND indexname LIKE '%Deletion%'
            """).ToArrayAsync(ct);
    }

    /// <summary>
    /// Un contexto con <c>mt_owner</c>, el rol que migra; <paramref name="serverOptions"/> suma opciones de la sesión
    /// (<c>-c clave=valor</c>), como un <c>statement_timeout</c> que corta.
    /// </summary>
    private static ApplicationDbContext AdminContext(ApiFactory factory, string? serverOptions = null)
    {
        var connectionString = new NpgsqlConnectionStringBuilder(factory.AdminConnectionString) { Options = serverOptions }.ConnectionString;
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(connectionString);
        options.UseOpenIddict<Guid>();
        return new ApplicationDbContext(options.Options, new TenantContext());
    }

    /// <returns>Si el índice es válido, o null si no está.</returns>
    private static async Task<bool?> IsValidAsync(ApiFactory factory, string index, CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(factory.AdminConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new NpgsqlCommand("""
            SELECT entry.indisvalid FROM pg_index entry JOIN pg_class named ON named.oid = entry.indexrelid
            WHERE entry.indrelid = 'platform."OutboxMessages"'::regclass AND named.relname = @index
            """, connection);
        command.Parameters.AddWithValue("index", index);
        return (bool?)await command.ExecuteScalarAsync(ct);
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

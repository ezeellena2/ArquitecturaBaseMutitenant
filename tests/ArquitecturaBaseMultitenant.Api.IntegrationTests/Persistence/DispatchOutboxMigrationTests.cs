using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Queues;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Persistence;

public sealed class DispatchOutboxMigrationTests
{
    private const string Previous = "20261214105731_GrowingTableLookupIndexes";

    [Fact]
    public async Task File_batches_keep_individual_history_and_refuse_to_drop_members()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var app = new ApiFactory { BackgroundJobs = false, ManualDispatch = true };
        await app.InitializeAsync();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(app.AdminConnectionString);
        options.UseOpenIddict<Guid>();
        await using var db = new ApplicationDbContext(options.Options, new NoTenant());
        var migrator = db.GetService<IMigrator>();
        const string before = "20261215181726_FileDispatchRoute";
        await migrator.MigrateAsync(before, ct);
        var id = Guid.NewGuid();
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO dispatch.dispatch_owner(origin) VALUES ('local');
            UPDATE dispatch.routes SET generation=2,rabbit=true,origin='local' WHERE family='files';
            INSERT INTO dispatch.dispatch_events(event_id,origin,effect_key,revision,contract,contract_version,queue,payload,route_generation)
            VALUES(gen_random_uuid(),'local',{id},1,'files.delete-stored-files',1,'files',
                   convert_to(jsonb_build_object('TenantId',null,'FileIds',ARRAY[{id}])::text,'UTF8'),2)
            """, ct);
        Assert.False(await CanRescueAsync());
        await migrator.MigrateAsync(null, ct);
        Assert.False(await CanRescueAsync());
        Assert.False(await db.Database.SqlQuery<bool>($"""
            SELECT has_table_privilege('mt_app','dispatch.file_members','SELECT,INSERT,UPDATE,DELETE')
                OR has_table_privilege('mt_app','dispatch.file_history','SELECT')
                OR has_function_privilege('mt_app','dispatch.route_files(uuid[],uuid,interval)','EXECUTE') AS "Value"
            """).SingleAsync(ct));
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO dispatch.dispatch_effects(origin,effect_key,revision,status,resolved_at)
            VALUES ('local',{id},1,'failed',clock_timestamp());
            """, ct);
        Assert.True(await CanRescueAsync());
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO dispatch.dispatch_events(event_id,origin,effect_key,revision,contract,contract_version,queue,payload,route_generation,file_count)
            VALUES(gen_random_uuid(),'local',{id},2,'files.delete-stored-files',1,'files',
                   convert_to(jsonb_build_object('TenantId',null,'FileIds',ARRAY[{id}])::text,'UTF8'),2,1);
            INSERT INTO dispatch.file_members(origin,file_id,revision,event_id)
            SELECT origin,effect_key,revision,event_id FROM dispatch.dispatch_events WHERE revision=2
            """, ct);
        Assert.False(await CanRescueAsync());
        var denied = await Assert.ThrowsAsync<PostgresException>(() => migrator.MigrateAsync(before, ct));
        Assert.Equal(PostgresErrorCodes.RaiseException, denied.SqlState);
        Assert.False(await CanRescueAsync());

        Task<bool> CanRescueAsync() => db.Database.SqlQuery<bool>($"""
            SELECT messaging.can_rescue_file({id},NULL) AS "Value"
            """).SingleAsync(ct);
    }

    [Fact]
    public async Task File_route_starts_inactive_and_refuses_to_lose_a_cutover_even_after_a_pause()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var app = new ApiFactory { ManualDispatch = true };
        await app.InitializeAsync();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(app.AdminConnectionString);
        options.UseOpenIddict<Guid>();
        await using var db = new ApplicationDbContext(options.Options, new NoTenant());
        Assert.False(db.Database.HasPendingModelChanges());
        var migrator = db.GetService<IMigrator>();
        const string before = "20261215150945_DispatchOutbox";
        await migrator.MigrateAsync(before, ct);
        Assert.True(await db.Database.SqlQuery<bool>($"""
            SELECT to_regclass('dispatch.routes') IS NULL AND to_regprocedure('messaging.route_files(uuid[],uuid,interval)') IS NULL AS "Value"
            """).SingleAsync(ct));
        await migrator.MigrateAsync(null, ct);
        Assert.True(await db.Database.SqlQuery<bool>($"""
            SELECT NOT rabbit AND generation=1 AND origin IS NULL
                AND NOT has_table_privilege('mt_app','dispatch.routes','SELECT,UPDATE')
                AND has_function_privilege('mt_app','messaging.route_files(uuid[],uuid,interval)','EXECUTE') AS "Value"
            FROM dispatch.routes WHERE family='files'
            """).SingleAsync(ct));
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO dispatch.dispatch_owner(origin) VALUES ('local');
            UPDATE dispatch.routes SET generation=2,rabbit=true,origin='local' WHERE family='files';
            UPDATE dispatch.routes SET generation=3,rabbit=false WHERE family='files'
            """, ct);
        var denied = await Assert.ThrowsAsync<PostgresException>(() => migrator.MigrateAsync(before, ct));
        Assert.Equal(PostgresErrorCodes.RaiseException, denied.SqlState);
        Assert.Equal(3L, await db.Database.SqlQuery<long>($"""
            SELECT generation AS "Value" FROM dispatch.routes WHERE family='files'
            """).SingleAsync(ct));
    }

    [Fact]
    public async Task Private_dispatch_is_additive_transactional_and_refuses_to_drop_work()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var isolated = new ApiFactory { ManualDispatch = true };
        await isolated.InitializeAsync();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(isolated.AdminConnectionString);
        options.UseOpenIddict<Guid>();
        await using var db = new ApplicationDbContext(options.Options, new NoTenant());
        var migrator = db.GetService<IMigrator>();
        await db.Database.ExecuteSqlAsync($"CREATE TABLE dispatch.other_object (dummy int)", ct);
        var foreign = await Assert.ThrowsAsync<PostgresException>(() => migrator.MigrateAsync(Previous, ct));
        Assert.Equal(PostgresErrorCodes.DependentObjectsStillExist, foreign.SqlState);
        Assert.True(await ExistsAsync());
        await db.Database.ExecuteSqlAsync($"DROP TABLE dispatch.other_object", ct);
        await migrator.MigrateAsync(Previous, ct);
        Assert.False(await ExistsAsync());
        await migrator.MigrateAsync(null, ct);
        Assert.True(await ExistsAsync());
        Assert.False(await db.Database.SqlQuery<bool>($"""
            SELECT has_schema_privilege('mt_app', 'dispatch', 'USAGE, CREATE') AS "Value"
            """).SingleAsync(ct));
        Assert.False(await db.Database.SqlQuery<bool>($"""
            SELECT bool_or(has_table_privilege('mt_app', 'dispatch.' || name, 'SELECT, INSERT, UPDATE, DELETE, TRUNCATE')) AS "Value"
            FROM unnest(ARRAY['dispatch_owner','dispatch_events','dispatch_effects']) AS name
            """).SingleAsync(ct));

        await using var listener = new NpgsqlConnection(isolated.AdminConnectionString);
        await listener.OpenAsync(ct);
        await using var listen = new NpgsqlCommand("LISTEN dispatch_ready", listener);
        await listen.ExecuteNonQueryAsync(ct);
        var notifications = 0;
        listener.Notification += (_, notice) =>
        {
            Assert.Empty(notice.Payload);
            notifications++;
        };
        await db.Database.ExecuteSqlAsync($"INSERT INTO dispatch.dispatch_owner(origin) VALUES ('test')", ct);
        FormattableString emit = $"""
            INSERT INTO dispatch.dispatch_events(event_id,origin,effect_key,revision,contract,contract_version,queue,payload)
            VALUES(gen_random_uuid(),'test',gen_random_uuid(),1,'example.signal',1,'work',decode('01','hex'))
            """;
        await using (var tx = await db.Database.BeginTransactionAsync(ct))
        {
            await db.Database.ExecuteSqlAsync(emit, ct);
            await tx.RollbackAsync(ct);
        }
        Assert.False(await listener.WaitAsync(150, ct));
        await db.Database.ExecuteSqlAsync(emit, ct);
        Assert.True(await listener.WaitAsync(3000, ct));
        Assert.Equal(1, notifications);
        var duplicate = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlAsync($"""
            INSERT INTO dispatch.dispatch_events(event_id, origin, effect_key, revision, contract, contract_version, queue, payload)
            SELECT gen_random_uuid(), origin, effect_key, revision, contract, contract_version, queue, payload FROM dispatch.dispatch_events
            """, ct));
        Assert.Equal(PostgresErrorCodes.UniqueViolation, duplicate.SqlState);
        var error = await Assert.ThrowsAsync<PostgresException>(() => migrator.MigrateAsync(Previous, ct));
        Assert.Equal(PostgresErrorCodes.RaiseException, error.SqlState);
        Assert.True(await ExistsAsync());

        await AssertDispatchAsync(isolated.AdminConnectionString, ct);

        Task<bool> ExistsAsync() => db.Database.SqlQuery<bool>($"""
            SELECT to_regclass('dispatch.dispatch_events') IS NOT NULL AS "Value"
            """).SingleAsync(ct);
    }

    /// <summary>
    /// Lo que tiene que pasar dentro de semanas no sale hacia RabbitMQ: si la cola se pierde en el medio, no se entera. Sale un día antes,
    /// con su fecha exacta. Lo que vence antes de un día sale enseguida, como siempre. El publicador es el mismo de la versión anterior.
    /// </summary>
    [Fact]
    public async Task A_distant_delivery_waits_in_the_database_until_a_day_before_its_date()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var app = new ApiFactory { BackgroundJobs = false, ManualDispatch = true };
        await app.InitializeAsync();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(app.AdminConnectionString);
        options.UseOpenIddict<Guid>();
        await using var context = new ApplicationDbContext(options.Options, new NoTenant());
        var migrator = context.GetService<IMigrator>();
        var migrations = context.Database.GetMigrations().ToArray();
        var index = Array.FindIndex(migrations, name => name.EndsWith("_HoldDistantDeliveries", StringComparison.Ordinal));
        Assert.True(index > 0);
        await using var db = NpgsqlDataSource.Create(app.AdminConnectionString);
        await using (var owner = db.CreateCommand("INSERT INTO dispatch.dispatch_owner(origin) VALUES ('test')")) await owner.ExecuteNonQueryAsync(ct);

        var now = await EmitAsync(null);
        var soon = await EmitAsync(TimeSpan.FromHours(23));
        var distant = await EmitAsync(TimeSpan.FromDays(30));
        Assert.Equal(TimeSpan.Zero, await SleepAsync());
        Assert.Equal(new[] { now, soon }.Order(), (await SelectAsync()).Order());

        // Publicado lo demás, duerme hasta un día antes de la fecha: sin mirar la base en el medio.
        await RunAsync("UPDATE dispatch.dispatch_events SET published_at=now(),published_by=1 WHERE retry_at IS NULL");
        Assert.InRange(await SleepAsync(), TimeSpan.FromDays(28.9), TimeSpan.FromDays(29));
        Assert.Empty(await SelectAsync());

        // Quien recupera al arrancar lo vuelve a pedir, con otro rastro y el reloj apenas corrido: ya está guardado. Otro aviso, no.
        Assert.Null(await TryEmitAsync(TimeSpan.FromDays(30) + TimeSpan.FromSeconds(1), "distant", "otro pedido"));
        Assert.NotNull(await TryEmitAsync(TimeSpan.FromDays(30), "another", null));
        Assert.NotNull(await TryEmitAsync(TimeSpan.FromDays(30) + TimeSpan.FromMinutes(1), "distant", null));
        await RunAsync("DELETE FROM dispatch.dispatch_events WHERE retry_at IS NOT NULL AND event_id<>'" + distant + "'");

        // Pasan veintinueve días.
        await RunAsync("UPDATE dispatch.dispatch_events SET delivery_at=delivery_at-interval '29 days',retry_at=retry_at-interval '29 days' WHERE retry_at IS NOT NULL");
        Assert.Equal(distant, Assert.Single(await SelectAsync()));
        await using (var due = db.CreateCommand("SELECT delivery_at-clock_timestamp() FROM dispatch.dispatch_events WHERE event_id=$1"))
        {
            due.Parameters.AddWithValue(distant);
            Assert.InRange(Assert.IsType<TimeSpan>(await due.ExecuteScalarAsync(ct)), TimeSpan.FromHours(23.9), TimeSpan.FromHours(24));
        }

        // Al volver atrás, lo retenido espera su salida y lo nuevo se comporta como antes.
        var held = await EmitAsync(TimeSpan.FromDays(10));
        await migrator.MigrateAsync(migrations[index - 1], ct);
        var immediate = await EmitAsync(TimeSpan.FromDays(10));
        var pending = await SelectAsync();
        Assert.Contains(immediate, pending);
        Assert.DoesNotContain(held, pending);
        await migrator.MigrateAsync(null, ct);
        Assert.False(context.Database.HasPendingModelChanges());

        async Task<Guid> EmitAsync(TimeSpan? delay) => Assert.IsType<Guid>(await TryEmitAsync(delay, "distant", null));

        // Como messaging.route_message: la clave del efecto es la del evento. Null si ya había uno igual guardado.
        async Task<object?> TryEmitAsync(TimeSpan? delay, string subject, string? trace)
        {
            await using var emit = db.CreateCommand("""
                INSERT INTO dispatch.dispatch_events(event_id,origin,effect_key,revision,contract,contract_version,queue,payload,delivery_at)
                SELECT key,'test',key,1,'example.signal',1,'work',
                    convert_to(jsonb_strip_nulls(jsonb_build_object('Subject',$2,'$traceparent',$3))::text,'UTF8'),clock_timestamp()+$1
                FROM gen_random_uuid() AS key RETURNING event_id
                """);
            emit.Parameters.AddWithValue(NpgsqlTypes.NpgsqlDbType.Interval, (object?)delay ?? DBNull.Value);
            emit.Parameters.AddWithValue(NpgsqlTypes.NpgsqlDbType.Text, subject);
            emit.Parameters.AddWithValue(NpgsqlTypes.NpgsqlDbType.Text, (object?)trace ?? DBNull.Value);
            return await emit.ExecuteScalarAsync(ct);
        }

        async Task<TimeSpan> SleepAsync()
        {
            await using var next = db.CreateCommand(DispatchSql.NextWork);
            next.Parameters.AddWithValue("test");
            return Assert.IsType<TimeSpan>(await next.ExecuteScalarAsync(ct));
        }

        async Task<Guid[]> SelectAsync()
        {
            await using var select = db.CreateCommand(DispatchSql.SelectPage);
            select.Parameters.AddWithValue("test");
            select.Parameters.AddWithValue(NpgsqlTypes.NpgsqlDbType.Uuid, DBNull.Value);
            select.Parameters.AddWithValue(64);
            var found = new List<Guid>();
            await using var reader = await select.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct)) found.Add(reader.GetGuid(0));
            return [.. found];
        }

        async Task RunAsync(string sql)
        {
            await using var command = db.CreateCommand(sql);
            await command.ExecuteNonQueryAsync(ct);
        }
    }

    private static async Task AssertDispatchAsync(string connectionString, CancellationToken ct)
    {
        await using var db = new NpgsqlConnection(connectionString);
        await db.OpenAsync(ct);
        await using var owner = new NpgsqlCommand(DispatchSql.TakeOwnership, db);
        owner.Parameters.AddWithValue("test");
        await using var ownership = await owner.ExecuteReaderAsync(ct);
        Assert.True(await ownership.ReadAsync(ct));
        var lineage = ownership.GetGuid(0);
        var generation = ownership.GetInt64(1);
        await ownership.CloseAsync();
        var platform = Assert.Single(await PageAsync(null));
        Assert.Equal(Guid.Empty, platform.Key);
        Assert.Single(await SaveAsync([platform.Id], generation));

        // Una entrega vencida y cuatro altas por clave. El sobrante de cada página rota entre los tres ámbitos.
        Guid[] keys = [Guid.Empty, Guid.Parse("00000000-0000-0000-0000-000000000001"), Guid.Parse("00000000-0000-0000-0000-000000000002")];
        await using var shared = new NpgsqlCommand("""
            INSERT INTO dispatch.dispatch_events(event_id,origin,effect_key,revision,contract,contract_version,queue,payload,tenant_id,retry_at)
            SELECT gen_random_uuid(),'test',gen_random_uuid(),1,'example.signal',1,'work',decode('01','hex'),
                nullif(k, '00000000-0000-0000-0000-000000000000'::uuid), CASE WHEN i=1 THEN now()-interval '1 second' END
            FROM unnest($1::uuid[]) k,generate_series(1,5) i
            """, db);
        shared.Parameters.AddWithValue(keys);
        await shared.ExecuteNonQueryAsync(ct);
        Guid? last = null;
        for (var offset = 0; offset < 15; offset += 5)
        {
            var batch = await PageAsync(last, 5);
            Assert.Equal(Enumerable.Range(offset, 5).Select(i => keys[i % keys.Length]), batch.Select(x => x.Key));
            Assert.Equal(5, (await SaveAsync(batch.Select(x => x.Id).ToArray(), generation)).Count);
            last = batch[^1].Key;
        }
        Assert.Empty(await PageAsync(last, 5));

        foreach (var orgs in new[] { 33, 64, 65, 129 })
        {
            await using var seed = new NpgsqlCommand("""
                INSERT INTO dispatch.dispatch_events(event_id,origin,effect_key,revision,contract,contract_version,queue,payload,tenant_id)
                SELECT gen_random_uuid(),'test',gen_random_uuid(),1,'example.signal',1,'work',decode('01','hex'),lpad(to_hex(i),32,'0')::uuid
                FROM generate_series(1,$1) i,generate_series(1,16) j
                """, db);
            seed.Parameters.AddWithValue(orgs);
            await seed.ExecuteNonQueryAsync(ct);
            Guid? cursor = null;
            var served = new List<Guid>();
            for (var round = 0; round < 6; round++)
            {
                var page = await PageAsync(cursor);
                Assert.Equal(64, page.Count);
                cursor = page[^1].Key;
                served.AddRange(page.Select(x => x.Key));
                var ids = page.Select(x => x.Id).ToArray();
                if (round == 0)
                {
                    Assert.Empty(await SaveAsync(ids, generation - 1));
                    Assert.Single(await SaveAsync([ids[0]], generation));
                    Assert.Equal(63, (await SaveAsync(ids, generation)).Count);
                }
                else
                {
                    Assert.Equal(64, (await SaveAsync(ids, generation)).Count);
                }
            }
            var counts = served.GroupBy(x => x).Select(group => group.Count()).ToArray();
            Assert.Equal(orgs, counts.Length);
            Assert.InRange(counts.Max() - counts.Min(), 0, 1);
            // El Down se detuvo al llegar al outbox. Las migraciones posteriores pueden haberse retirado.
            await using var clear = new NpgsqlCommand("DELETE FROM dispatch.dispatch_events WHERE origin='test'", db);
            await clear.ExecuteNonQueryAsync(ct);
        }

        await using var load = new NpgsqlCommand("""
            INSERT INTO dispatch.dispatch_events(event_id,origin,effect_key,revision,contract,contract_version,queue,payload,tenant_id,retry_at)
            SELECT gen_random_uuid(),'test',gen_random_uuid(),1,'example.signal',1,'work',decode('01','hex'),lpad(to_hex(i),32,'0')::uuid,
                CASE WHEN i<=500 THEN now()+interval '5 minutes' END
            FROM generate_series(1,501) i,generate_series(1,100) j WHERE i<=500 OR j=1;
            ANALYZE dispatch.dispatch_events
            """, db);
        await load.ExecuteNonQueryAsync(ct);
        var fresh = Assert.Single(await PageAsync(null));
        await using var alarm = new NpgsqlCommand(DispatchSql.NextRetry, db);
        alarm.Parameters.AddWithValue("test");
        Assert.True((TimeSpan)(await alarm.ExecuteScalarAsync(ct))! > TimeSpan.Zero);
        await using var expire = new NpgsqlCommand("""
            UPDATE dispatch.dispatch_events SET retry_at=now()-interval '1 second'
            WHERE event_id IN (SELECT event_id FROM dispatch.dispatch_events WHERE retry_at IS NOT NULL LIMIT 1)
            """, db);
        await expire.ExecuteNonQueryAsync(ct);
        var mixed = await PageAsync(null);
        Assert.Equal(2, mixed.Count);
        Assert.Contains(fresh, mixed);

        await using var burst = new NpgsqlCommand("""
            INSERT INTO dispatch.dispatch_events(event_id,origin,effect_key,revision,contract,contract_version,queue,payload,tenant_id)
            SELECT gen_random_uuid(),'test',gen_random_uuid(),1,'example.signal',1,'work',decode('01','hex'),lpad(to_hex(i),32,'0')::uuid
            FROM generate_series(502,601) i,generate_series(1,500) j;
            ANALYZE dispatch.dispatch_events
            """, db);
        await burst.ExecuteNonQueryAsync(ct);
        var active = await PageAsync(null);
        Assert.Equal(64, active.Count);
        Assert.Contains(fresh, active);
        Assert.Equal(64, active.Select(entry => entry.Key).Distinct().Count());
        await using var explain = new NpgsqlCommand("EXPLAIN (ANALYZE, BUFFERS) " + DispatchSql.SelectPage, db);
        explain.Parameters.AddWithValue("test");
        explain.Parameters.AddWithValue(NpgsqlTypes.NpgsqlDbType.Uuid, DBNull.Value);
        explain.Parameters.AddWithValue(64);
        await using var plan = await explain.ExecuteReaderAsync(ct);
        var lines = new List<string>();
        while (await plan.ReadAsync(ct)) lines.Add(plan.GetString(0));
        Assert.Contains(lines, line => line.Contains("ix_dispatch_fresh", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("ix_dispatch_retry", StringComparison.Ordinal));

        async Task<List<(Guid Id, Guid Key)>> PageAsync(Guid? after, int capacity = 64)
        {
            await using var query = new NpgsqlCommand(DispatchSql.SelectPage, db);
            query.Parameters.AddWithValue("test");
            query.Parameters.AddWithValue(NpgsqlTypes.NpgsqlDbType.Uuid, (object?)after ?? DBNull.Value);
            query.Parameters.AddWithValue(capacity);
            await using var rows = await query.ExecuteReaderAsync(ct);
            var page = new List<(Guid, Guid)>();
            Assert.Equal(5, rows.FieldCount);
            while (await rows.ReadAsync(ct)) page.Add((rows.GetGuid(0), rows.GetGuid(4)));
            return page;
        }

        async Task<List<Guid>> SaveAsync(Guid[] ids, long epoch)
        {
            await using var save = new NpgsqlCommand(DispatchSql.Save, db);
            save.Parameters.AddWithValue("test");
            save.Parameters.AddWithValue(lineage);
            save.Parameters.AddWithValue(epoch);
            save.Parameters.AddWithValue(ids);
            save.Parameters.AddWithValue(Enumerable.Repeat("ok", ids.Length).ToArray());
            await using var rows = await save.ExecuteReaderAsync(ct);
            var saved = new List<Guid>();
            while (await rows.ReadAsync(ct)) saved.Add(rows.GetGuid(0));
            return saved;
        }
    }

    private sealed class NoTenant : ITenantContext
    {
        public Guid? TenantId => null;
        public TenantKind? TenantKind => null;
        public Guid RequiredTenantId => throw new InvalidOperationException("No tenant.");
    }
}

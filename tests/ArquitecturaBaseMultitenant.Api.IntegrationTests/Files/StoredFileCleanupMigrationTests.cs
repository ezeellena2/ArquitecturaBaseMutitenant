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

    [Fact]
    public async Task Rescuing_abandoned_deletions_keeps_the_functions_both_versions_call_and_reverts_without_losing_history()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var isolated = new ApiFactory { ManualDispatch = true };
        await isolated.InitializeAsync();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(isolated.AdminConnectionString);
        options.UseOpenIddict<Guid>();
        await using var db = new ApplicationDbContext(options.Options, new TenantContext());
        var migrator = db.GetService<IMigrator>();
        var migrations = db.Database.GetMigrations().ToArray();
        var index = Array.FindIndex(migrations, name => name.EndsWith("_RescueAbandonedFileDeletions", StringComparison.Ordinal));
        Assert.True(index > 0);
        var previous = migrations[index - 1];
        await migrator.MigrateAsync(previous, ct);

        // Pedidos individuales, como los que guardó la versión anterior a los lotes.
        string[] states = ["pending", "ready", "done", "failed", "review", "expired", "held"];
        var files = states.ToDictionary(state => state, _ => Guid.CreateVersion7(), StringComparer.Ordinal);
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO dispatch.dispatch_owner(origin) VALUES ('local');
            UPDATE dispatch.routes SET generation=2,rabbit=true,origin='local' WHERE family='files';
            INSERT INTO dispatch.dispatch_events(event_id,origin,effect_key,revision,contract,contract_version,queue,payload,route_generation)
            SELECT gen_random_uuid(),'local',id,1,'files.delete-stored-files',1,'files',
                convert_to(jsonb_build_object('TenantId',null,'FileIds',ARRAY[id])::text,'UTF8'),2
            FROM unnest({files.Values.ToArray()}) id;
            INSERT INTO dispatch.dispatch_effects(origin,effect_key,revision,status,resolved_at,attempt_token,lease_expires_at)
            SELECT 'local',id,1,CASE WHEN state IN ('expired','held') THEN 'sending' ELSE state END,
                CASE WHEN state IN ('done','failed') THEN clock_timestamp() END,
                CASE WHEN state IN ('expired','held') THEN gen_random_uuid() END,
                CASE state WHEN 'expired' THEN clock_timestamp()-interval '1 minute' WHEN 'held' THEN clock_timestamp()+interval '1 hour' END
            FROM unnest({files.Values.ToArray()},{files.Keys.ToArray()}) f(id,state) WHERE state<>'pending'
            """, ct);
        await using var runtime = await RuntimeRoleConnection.OpenAsync(isolated.RuntimeConnectionString, null, ct);
        var original = await DefinitionsAsync();
        var called = await FunctionIdsAsync();
        Assert.Equal(["failed"], await RescuableAsync());

        await migrator.MigrateAsync(migrations[index], ct);
        Assert.Equal(["expired", "failed", "review"], await RescuableAsync());
        // La versión anterior sigue llamando a las mismas funciones, y el historial sigue siendo privado.
        Assert.Equal(called, await FunctionIdsAsync());
        Assert.True(await PrivateHistoryAsync());

        await migrator.MigrateAsync(previous, ct);
        Assert.Equal(["failed"], await RescuableAsync());
        Assert.Equal(original, await DefinitionsAsync());
        Assert.True(await PrivateHistoryAsync());

        await migrator.MigrateAsync(cancellationToken: ct);
        Assert.Equal(["expired", "failed", "review"], await RescuableAsync());
        Assert.Equal(states.Length - 1, await db.Database.SqlQuery<int>($"""
            SELECT count(*)::int AS "Value" FROM dispatch.dispatch_effects
            """).SingleAsync(ct));
        Assert.False(db.Database.HasPendingModelChanges());

        async Task<string[]> RescuableAsync()
        {
            var found = new List<string>();
            foreach (var (state, id) in files)
            {
                await using var ask = new NpgsqlCommand("SELECT messaging.can_rescue_file($1,NULL)", runtime);
                ask.Parameters.AddWithValue(id);
                if (await ask.ExecuteScalarAsync(ct) is true) found.Add(state);
            }

            return [.. found.Order(StringComparer.Ordinal)];
        }

        Task<string> DefinitionsAsync() => ReadDefinitionsAsync(db, ct);
        Task<string> FunctionIdsAsync() => ReadFunctionIdsAsync(db, ct);
        Task<bool> PrivateHistoryAsync() => ReadHistoryPrivacyAsync(db, ct);
    }

    [Fact]
    public async Task Rescuing_lost_deletions_keeps_the_functions_both_versions_call_and_reverts_exactly()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var isolated = new ApiFactory { ManualDispatch = true };
        await isolated.InitializeAsync();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(isolated.AdminConnectionString);
        options.UseOpenIddict<Guid>();
        await using var db = new ApplicationDbContext(options.Options, new TenantContext());
        var migrator = db.GetService<IMigrator>();
        var migrations = db.Database.GetMigrations().ToArray();
        var index = Array.FindIndex(migrations, name => name.EndsWith("_RescueLostFileDeletions", StringComparison.Ordinal));
        Assert.True(index > 0);
        await migrator.MigrateAsync(migrations[index - 1], ct);

        string[] states = ["unpublished", "recent", "later", "retrying", "lost", "forgotten", "finished"];
        var files = states.ToDictionary(state => state, _ => Guid.CreateVersion7(), StringComparer.Ordinal);
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO dispatch.dispatch_owner(origin) VALUES ('local');
            UPDATE dispatch.routes SET generation=2,rabbit=true,origin='local' WHERE family='files';
            INSERT INTO dispatch.dispatch_events(event_id,origin,effect_key,revision,contract,contract_version,queue,payload,route_generation,
                published_at,published_by,delivery_at)
            SELECT gen_random_uuid(),'local',id,1,'files.delete-stored-files',1,'files',
                convert_to(jsonb_build_object('TenantId',null,'FileIds',ARRAY[id])::text,'UTF8'),2,
                CASE state WHEN 'unpublished' THEN NULL WHEN 'recent' THEN clock_timestamp() ELSE clock_timestamp()-interval '2 days' END,
                CASE WHEN state<>'unpublished' THEN 1 END,CASE state WHEN 'later' THEN clock_timestamp()+interval '1 hour' END
            FROM unnest({files.Values.ToArray()},{files.Keys.ToArray()}) f(id,state);
            INSERT INTO dispatch.dispatch_effects(origin,effect_key,revision,status,not_before,resolved_at)
            SELECT 'local',id,1,CASE state WHEN 'finished' THEN 'done' ELSE 'ready' END,
                CASE state WHEN 'retrying' THEN clock_timestamp()+interval '1 hour' WHEN 'forgotten' THEN clock_timestamp()-interval '25 hours' END,
                CASE state WHEN 'finished' THEN clock_timestamp()-interval '2 days' END
            FROM unnest({files.Values.ToArray()},{files.Keys.ToArray()}) f(id,state) WHERE state IN ('retrying','forgotten','finished')
            """, ct);
        await using var runtime = await RuntimeRoleConnection.OpenAsync(isolated.RuntimeConnectionString, null, ct);
        var original = await DefinitionsAsync();
        var called = await FunctionIdsAsync();
        Assert.Empty(await RescuableAsync());

        await migrator.MigrateAsync(migrations[index], ct);
        Assert.Equal(["forgotten", "lost"], await RescuableAsync());
        Assert.Equal(called, await FunctionIdsAsync());
        Assert.True(await IsHistoryPrivateAsync());

        await migrator.MigrateAsync(migrations[index - 1], ct);
        Assert.Empty(await RescuableAsync());
        Assert.Equal(original, await DefinitionsAsync());
        Assert.True(await IsHistoryPrivateAsync());

        await migrator.MigrateAsync(cancellationToken: ct);
        Assert.Equal(["forgotten", "lost"], await RescuableAsync());

        async Task<string[]> RescuableAsync()
        {
            var found = new List<string>();
            foreach (var (state, id) in files)
            {
                await using var ask = new NpgsqlCommand("SELECT messaging.can_rescue_file($1,NULL)", runtime);
                ask.Parameters.AddWithValue(id);
                if (await ask.ExecuteScalarAsync(ct) is true) found.Add(state);
            }

            return [.. found.Order(StringComparer.Ordinal)];
        }

        Task<string> DefinitionsAsync() => ReadDefinitionsAsync(db, ct);
        Task<string> FunctionIdsAsync() => ReadFunctionIdsAsync(db, ct);
        Task<bool> IsHistoryPrivateAsync() => ReadHistoryPrivacyAsync(db, ct);
    }

    private static Task<string> ReadDefinitionsAsync(ApplicationDbContext db, CancellationToken ct) => db.Database.SqlQuery<string>($"""
        SELECT pg_get_functiondef('messaging.route_files(uuid[],uuid,interval)'::regprocedure)
            || pg_get_functiondef('messaging.can_rescue_file(uuid,uuid)'::regprocedure)
            || pg_get_viewdef('dispatch.file_history'::regclass) AS "Value"
        """).SingleAsync(ct);

    private static Task<string> ReadFunctionIdsAsync(ApplicationDbContext db, CancellationToken ct) => db.Database.SqlQuery<string>($"""
        SELECT 'messaging.route_files(uuid[],uuid,interval)'::regprocedure::oid::text || ' '
            || 'messaging.can_rescue_file(uuid,uuid)'::regprocedure::oid::text AS "Value"
        """).SingleAsync(ct);

    private static Task<bool> ReadHistoryPrivacyAsync(ApplicationDbContext db, CancellationToken ct) => db.Database.SqlQuery<bool>($"""
        SELECT has_function_privilege('mt_app','messaging.route_files(uuid[],uuid,interval)','EXECUTE')
            AND has_function_privilege('mt_app','messaging.can_rescue_file(uuid,uuid)','EXECUTE')
            AND NOT has_table_privilege('mt_app','dispatch.file_history','SELECT') AS "Value"
        """).SingleAsync(ct);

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

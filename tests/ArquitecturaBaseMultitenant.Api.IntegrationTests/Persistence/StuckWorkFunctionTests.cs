using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Persistence;

/// <summary>TR-05. La aplicación solo ve agregados sin organización activa. El historial privado sobrevive al Down.</summary>
public sealed class StuckWorkFunctionTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static readonly DateTime Now = new(2026, 12, 27, 15, 0, 0, DateTimeKind.Utc);
    private const string Catalog = """
        {
          "slow":{"function":"shared","timeout":1800,"resolution":"Itself"},
          "fast":{"function":"shared","timeout":60,"resolution":"Itself"},
          "signal":{"function":"drain","timeout":10,"resolution":"LaterByOrganization"},
          "assistant.execute-turn":{"function":"assistant","timeout":60,"resolution":"SameWork"},
          "forms.execute-publication":{"function":"forms","timeout":60,"resolution":"SameWork"},
          "whatsapp.trigger-broadcast":{"function":"broadcasts","timeout":60,"resolution":"SameSubject"},
          "files.delete-stored-files":{"function":"files","timeout":60,"resolution":"FilesReleased"}
        }
        """;

    private const string Work = """
        SELECT * FROM messaging.read_stuck_work(
            $1, $1 - interval '30 days', $1 - interval '2 minutes', $1 - interval '5 minutes',
            $1 - interval '2 minutes', $2::jsonb, 1000)
        """;
    private const string Files = "SELECT * FROM tenant.read_stuck_files($1 - interval '1 hour', $1 - interval '30 days', 1000)";
    private const string Broadcasts = "SELECT * FROM tenant.read_stuck_broadcasts($1, $1 - interval '30 days', 1000, $2)";

    [Fact]
    public async Task Only_platform_reads_counts_and_dates_and_down_preserves_dispatch()
    {
        await using var app = ApiFactory.ForSchemaMigration(backgroundJobs: false);
        await app.InitializeAsync();
        await using var db = Owner(app);
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO dispatch.dispatch_owner(origin) VALUES ('panel');
            INSERT INTO dispatch.dispatch_events(event_id,origin,effect_key,revision,contract,contract_version,queue,payload,inserted_at)
            VALUES (gen_random_uuid(),'panel',gen_random_uuid(),1,'fast',1,'queue','private',{Now.AddHours(-1)});
            """, Ct);
        await using var runtime = await RuntimeRoleConnection.OpenAsync(app.RuntimeConnectionString, null, Ct);
        await using var scoped = await RuntimeRoleConnection.OpenAsync(app.RuntimeConnectionString, Guid.NewGuid(), Ct);
        foreach (var sql in new[] { Work, Files, Broadcasts })
        {
            await using var valid = Query(runtime, sql);
            await using var data = await valid.ExecuteReaderAsync(Ct);
            string[] columns = sql == Work
                ? ["contract", "queue", "kind", "items", "organizations", "since_utc", "older"]
                : ["items", "organizations", "people", "since_utc", "older"];
            Assert.Equal(columns, Enumerable.Range(0, data.FieldCount).Select(data.GetName));
            Assert.DoesNotContain(Enumerable.Range(0, data.FieldCount), i => data.GetFieldType(i) == typeof(Guid));
            Assert.True(await data.ReadAsync(Ct));

            await using var denied = Query(scoped, sql);
            var error = await Assert.ThrowsAsync<PostgresException>(() => denied.ExecuteNonQueryAsync(Ct));
            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, error.SqlState);
        }

        await using var direct = new NpgsqlCommand("SELECT * FROM dispatch.dispatch_events", runtime);
        var forbidden = await Assert.ThrowsAsync<PostgresException>(() => direct.ExecuteNonQueryAsync(Ct));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, forbidden.SqlState);
        Assert.True(await db.Database.SqlQuery<bool>($"""
            SELECT count(*)=3 AND bool_and(p.prosecdef AND p.proconfig @> ARRAY['search_path=pg_catalog, pg_temp']
              AND has_function_privilege('mt_app',p.oid,'EXECUTE')
              AND NOT EXISTS (SELECT FROM aclexplode(p.proacl) a WHERE a.grantee NOT IN (p.proowner,'mt_app'::regrole::oid)))
              AND NOT has_schema_privilege('mt_app','dispatch','USAGE') AS "Value"
            FROM pg_proc p WHERE p.proname IN ('read_stuck_work','read_stuck_files','read_stuck_broadcasts')
            """).SingleAsync(Ct));
        var migrations = db.Database.GetMigrations().ToArray();
        var index = Array.FindIndex(migrations, name => name.EndsWith("_PlatformScheduledJobRuns", StringComparison.Ordinal));
        Assert.True(index > 0);
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync(migrations[index - 1], Ct);
        var broadcastId = Guid.NewGuid();
        var payload = JsonSerializer.SerializeToUtf8Bytes(new { BroadcastId = broadcastId });
        Assert.True(await db.Database.SqlQuery<bool>($"""
            SELECT NOT EXISTS (SELECT FROM pg_proc WHERE proname IN ('read_stuck_work','read_stuck_files','read_stuck_broadcasts'))
              AND NOT EXISTS (SELECT FROM pg_indexes WHERE indexname LIKE 'ix_stuck_%')
              AND dispatch.work_id('whatsapp.trigger-broadcast',{payload}) IS NULL
              AND to_regclass('dispatch.unclaimed_events') IS NULL
              AND EXISTS (SELECT FROM dispatch.dispatch_events WHERE origin='panel' AND payload='private') AS "Value"
            """).SingleAsync(Ct));
        // Una versión sin el panel publica durante la reversión. Al subir debe aparecer incluso fuera de la ventana.
        await db.Database.ExecuteSqlAsync($"""
            UPDATE dispatch.dispatch_events SET inserted_at={Now.AddDays(-32)},published_at={Now.AddDays(-31)},published_by=1
            WHERE origin='panel';
            """, Ct);
        // El índice concurrente de la segunda migración tiene que reconocer las difusiones ya guardadas.
        await migrator.MigrateAsync(migrations[index], Ct);
        Assert.True(await db.Database.SqlQuery<bool>($"""
            SELECT dispatch.work_id('whatsapp.trigger-broadcast',{payload})={broadcastId} AS "Value"
            """).SingleAsync(Ct));
        await migrator.MigrateAsync(cancellationToken: Ct);
        var old = Assert.Single(await ReadAsync(runtime));
        Assert.Equal("unclaimed", old.Kind);
        Assert.True(old.Older);
        Assert.True(await db.Database.SqlQuery<bool>($"""
            SELECT count(*)=1 AND NOT has_table_privilege('mt_app','dispatch.unclaimed_events','SELECT') AS "Value"
            FROM dispatch.unclaimed_events WHERE origin='panel'
            """).SingleAsync(Ct));
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO dispatch.dispatch_effects(origin,effect_key,revision,status,resolved_at)
            SELECT origin,effect_key,revision,'done',{Now} FROM dispatch.dispatch_events WHERE origin='panel';
            """, Ct);
        Assert.Empty(await ReadAsync(runtime));
        Assert.False(await db.Database.SqlQuery<bool>($"""
            SELECT EXISTS (SELECT FROM dispatch.unclaimed_events WHERE origin='panel') AS "Value"
            """).SingleAsync(Ct));
    }

    [Fact]
    public async Task Due_time_drives_the_window_and_each_delivery_clock_is_independent()
    {
        await using var app = new ApiFactory { ManualDispatch = true, BackgroundJobs = false };
        await app.InitializeAsync();
        await using var db = Owner(app);
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO dispatch.dispatch_owner(origin) VALUES ('panel');
            INSERT INTO dispatch.dispatch_events(event_id,origin,effect_key,revision,contract,contract_version,queue,payload,
                tenant_id,inserted_at,delivery_at,published_at,published_by,quarantined)
            SELECT gen_random_uuid(),'panel',gen_random_uuid(),1,name,1,queue,'private',scope,{Now}-age,{Now}-due,
                CASE WHEN sent THEN {Now}-age END, CASE WHEN sent THEN 1 END,queue='invalid'
            FROM (VALUES
                ('fast','no-publisher',{first},interval '3 minutes',NULL,false),
                ('fast','allow-publication',{first},interval '1 minute',NULL,false),
                ('fast','no-listener',{first},interval '2 days',NULL,true),
                ('fast','failed',{second},interval '3 hours',NULL,true),
                ('fast','expired',{second},interval '4 hours',NULL,true),
                ('fast','allow-lease',{first},interval '4 hours',NULL,true),
                ('fast','invalid',{first},interval '3 hours',NULL,false),
                ('fast','tomorrow',{first},interval '40 days',interval '-1 day',true),
                ('fast','yesterday',{first},interval '40 days',interval '1 day',true),
                ('fast','boundary',{first},interval '30 days',NULL,true),
                ('fast','old',gen_random_uuid(),interval '31 days',NULL,true),
                ('slow','timeout',{first},interval '34 minutes',NULL,true),
                ('slow','overdue',{first},interval '36 minutes',NULL,true),
                ('fast','retry',{first},interval '2 hours',NULL,true),
                ('fast','review',{first},interval '2 hours',NULL,true),
                ('fast','finished',{first},interval '2 hours',NULL,true),
                ('future.version','unknown',NULL,interval '1 day',NULL,false)
            ) AS scenarios(name,queue,scope,age,due,sent);
            INSERT INTO dispatch.dispatch_effects(origin,effect_key,revision,tenant_id,status,resolved_at,attempt_token,lease_expires_at,attempts,not_before)
            SELECT origin,effect_key,revision,tenant_id,
                CASE queue WHEN 'failed' THEN 'failed' WHEN 'finished' THEN 'done' WHEN 'review' THEN 'review'
                     WHEN 'retry' THEN 'ready' ELSE 'sending' END,
                CASE WHEN queue IN ('failed','finished') THEN {Now} END,
                CASE WHEN queue IN ('expired','allow-lease') THEN gen_random_uuid() END,
                CASE queue WHEN 'expired' THEN {Now}-interval '3 minutes' WHEN 'allow-lease' THEN {Now}-interval '1 minute' END,
                1, CASE WHEN queue='retry' THEN {Now}+interval '5 minutes' END
            FROM dispatch.dispatch_events WHERE origin='panel' AND queue IN ('failed','finished','expired','allow-lease','review','retry');
            """, Ct);
        await using var runtime = await RuntimeRoleConnection.OpenAsync(app.RuntimeConnectionString, null, Ct);
        var rows = (await ReadAsync(runtime)).ToDictionary(row => row.Queue);
        Assert.Equal(12, rows.Count);
        Assert.Equal("unpublished", rows["no-publisher"].Kind);
        Assert.Equal("unclaimed", rows["no-listener"].Kind);
        Assert.Equal("exhausted", rows["failed"].Kind);
        Assert.Equal("interrupted", rows["expired"].Kind);
        Assert.Equal("unreadable", rows["invalid"].Kind);
        Assert.Equal("retrying", rows["retry"].Kind);
        Assert.Equal("uncertain", rows["review"].Kind);
        Assert.Equal("unclaimed", rows["overdue"].Kind);
        Assert.Equal("unclaimed", rows["yesterday"].Kind);
        Assert.Equal(Now.AddDays(-1), rows["yesterday"].SinceUtc);
        Assert.False(rows["boundary"].Older);
        Assert.True(rows["old"].Older);
        Assert.Equal("future.version", rows["unknown"].Contract);
        Assert.Null(rows["unknown"].Organizations);
        Assert.All(rows.Values.Where(row => !row.Older && row.Contract != "future.version"), row => Assert.Equal(2, row.Organizations));
    }

    [Fact]
    public async Task A_different_organization_subject_or_unfinished_replacement_cannot_resolve_a_message()
    {
        await using var app = new ApiFactory { ManualDispatch = true, BackgroundJobs = false };
        await app.InitializeAsync();
        await using var db = Owner(app);
        var org = Guid.NewGuid();
        var subject = Guid.NewGuid();
        var revision = Guid.NewGuid();
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO dispatch.dispatch_owner(origin) VALUES ('panel');
            INSERT INTO dispatch.dispatch_events(event_id,origin,effect_key,revision,contract,contract_version,queue,payload,
                tenant_id,inserted_at,published_at,published_by)
            SELECT gen_random_uuid(),'panel',coalesce(effect,gen_random_uuid()),rev,name,version,queue,
                CASE WHEN malformed THEN decode('ffff','hex')
                    ELSE convert_to(jsonb_build_object('BroadcastId',id,'PublicationId',id,'TurnId',id)::text,'UTF8') END,
                scope,{Now}-age,{Now}-age,1
            FROM (VALUES
                ('fast','first',{org},NULL::uuid,{revision},1,1,interval '3 days',false),
                ('fast','replacement',{org},NULL,{revision},2,2,interval '1 day',false),
                ('signal','first',{org},NULL,NULL,1,1,interval '3 days',false),
                ('signal','other',gen_random_uuid(),NULL,NULL,1,1,interval '1 day',false),
                ('signal','earlier',{org},NULL,NULL,1,1,interval '4 days',false),
                ('signal','replacement',{org},NULL,NULL,1,2,interval '1 day',false),
                ('assistant.execute-turn','first',NULL,{subject},NULL,1,1,interval '3 days',false),
                ('assistant.execute-turn','replacement',NULL,{subject},NULL,1,1,interval '1 day',false),
                ('forms.execute-publication','first',NULL,{subject},NULL,1,1,interval '3 days',false),
                ('forms.execute-publication','replacement',NULL,{subject},NULL,1,1,interval '1 day',false),
                ('whatsapp.trigger-broadcast','first',{org},{subject},NULL,1,1,interval '3 days',false),
                ('whatsapp.trigger-broadcast','invalid',{org},NULL,NULL,1,1,interval '3 days',true),
                ('whatsapp.trigger-broadcast','other',{org},gen_random_uuid(),NULL,1,1,interval '1 day',false),
                ('whatsapp.trigger-broadcast','replacement',{org},{subject},NULL,1,1,interval '1 day',false)
            ) AS scenarios(name,queue,scope,id,effect,rev,version,age,malformed);
            INSERT INTO dispatch.dispatch_effects(origin,effect_key,revision,tenant_id,status,resolved_at)
            SELECT origin,effect_key,revision,tenant_id,CASE WHEN queue IN ('first','invalid') THEN 'failed' ELSE 'done' END,{Now}
            FROM dispatch.dispatch_events WHERE origin='panel' AND queue<>'replacement';
            """, Ct);
        await using var runtime = await RuntimeRoleConnection.OpenAsync(app.RuntimeConnectionString, null, Ct);
        var before = await ReadAsync(runtime);
        Assert.Equal(5, before.Count(row => row.Queue == "first"));
        Assert.Equal(5, before.Count(row => row.Queue == "replacement"));
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO dispatch.dispatch_effects(origin,effect_key,revision,tenant_id,status,resolved_at)
            SELECT origin,effect_key,revision,tenant_id,'done',{Now}
            FROM dispatch.dispatch_events WHERE origin='panel' AND queue='replacement';
            """, Ct);
        Assert.Equal("invalid", Assert.Single(await ReadAsync(runtime)).Queue);
    }

    [Theory]
    [InlineData("assistant.execute-turn", "TurnId")]
    [InlineData("forms.execute-publication", "PublicationId")]
    public async Task Only_a_later_completed_request_can_resolve_the_same_work(string contract, string property)
    {
        await using var app = new ApiFactory { ManualDispatch = true, BackgroundJobs = false };
        await app.InitializeAsync();
        await using var db = Owner(app);
        var work = Guid.NewGuid();
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO dispatch.dispatch_owner(origin) VALUES ('panel');
            INSERT INTO dispatch.dispatch_events(event_id,origin,effect_key,revision,contract,contract_version,queue,payload,
                inserted_at,published_at,published_by)
            SELECT gen_random_uuid(),'panel',gen_random_uuid(),1,{contract},1,queue,
                convert_to(jsonb_build_object({property}::text,{work}::uuid)::text,'UTF8'),{Now}-age,{Now}-age,1
            FROM (VALUES ('first',interval '4 hours'),('done',interval '3 hours'),
                ('same-time',interval '3 hours'),('last',interval '2 hours')) AS requests(queue,age);
            INSERT INTO dispatch.dispatch_effects(origin,effect_key,revision,status,resolved_at)
            SELECT origin,effect_key,revision,'done',{Now.AddHours(-3)}
            FROM dispatch.dispatch_events WHERE origin='panel' AND queue='done';
            """, Ct);
        await using var runtime = await RuntimeRoleConnection.OpenAsync(app.RuntimeConnectionString, null, Ct);
        var pending = await ReadAsync(runtime);
        Assert.Equal(["last", "same-time"], pending.Select(row => row.Queue).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task A_partially_deleted_batch_stays_visible_and_counts_include_both_file_stores()
    {
        await using var app = new ApiFactory { ManualDispatch = true, BackgroundJobs = false };
        await app.InitializeAsync();
        await using var db = Owner(app);
        var tenant = Guid.NewGuid();
        var file = Guid.NewGuid();
        var platformFile = Guid.NewGuid();
        var batch = Guid.NewGuid();
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO platform."Tenants" ("Id","Name","Kind","Status","RegistrationSource")
            VALUES ({tenant},'Panel','Business','Active','Platform');
            INSERT INTO dispatch.dispatch_owner(origin) VALUES ('panel');
            INSERT INTO dispatch.dispatch_events(event_id,origin,effect_key,revision,contract,contract_version,queue,payload,
                tenant_id,inserted_at,file_count,route_generation,quarantined)
            VALUES ({batch},'panel',gen_random_uuid(),1,'files.delete-stored-files',1,'files','private',{tenant},{Now.AddHours(-2)},2,1,true),
                   (gen_random_uuid(),'panel',{platformFile},1,'files.delete-stored-files',1,'files','private',NULL,{Now.AddHours(-2)},NULL,1,true);
            INSERT INTO dispatch.file_members VALUES ('panel',{file},1,{batch}),('panel',gen_random_uuid(),1,{batch});
            INSERT INTO platform."PlatformStoredFiles" ("Id","Use","StorageKey","FileName","MediaType","ByteLength","Sha256","CreatedAtUtc","ReleasedAtUtc")
            VALUES ({platformFile},'assistant:chat',{Guid.NewGuid().ToString("N")},'a','application/pdf',1,repeat('a',64),{Now.AddHours(-4)},{Now.AddHours(-3)});
            """, Ct);
        await using (var transaction = await db.Database.BeginTransactionAsync(Ct))
        {
            await db.Database.ExecuteSqlAsync($"SELECT set_config('app.tenant_id',{tenant.ToString()},true)", Ct);
            await db.Database.ExecuteSqlAsync($"""
                INSERT INTO tenant."StoredFiles"
                    ("TenantId","Id","Use","StorageKey","FileName","MediaType","ByteLength","Sha256","CreatedAtUtc","ReleasedAtUtc")
                SELECT {tenant},id,'forms:record',replace(gen_random_uuid()::text,'-',''),'a','application/pdf',1,repeat('a',64),{Now.AddDays(-40)},released
                FROM (VALUES ({file},{Now.AddHours(-2)}),(gen_random_uuid(),{Now.AddMinutes(-59)}),(gen_random_uuid(),{Now.AddDays(-31)})) AS fixtures(id,released)
                """, Ct);
            await transaction.CommitAsync(Ct);
        }

        await using var runtime = await RuntimeRoleConnection.OpenAsync(app.RuntimeConnectionString, null, Ct);
        Assert.Equal(2, Assert.Single(await ReadAsync(runtime)).Items);
        Assert.Equal(new Totals(2, 1, null, Now.AddHours(-3), 1), await TotalsAsync(runtime, Files));
        await db.Database.ExecuteSqlAsync($"""DELETE FROM platform."PlatformStoredFiles" WHERE "Id"={platformFile}""", Ct);
        Assert.Equal(1, Assert.Single(await ReadAsync(runtime)).Items);
        await using var own = await RuntimeRoleConnection.OpenAsync(app.RuntimeConnectionString, tenant, Ct);
        await using var remove = new NpgsqlCommand("""DELETE FROM tenant."StoredFiles" WHERE "Id"=$1""", own);
        remove.Parameters.AddWithValue(file);
        Assert.Equal(1, await remove.ExecuteNonQueryAsync(Ct));
        Assert.Empty(await ReadAsync(runtime));
        Assert.Equal(new Totals(0, 0, null, null, 1), await TotalsAsync(runtime, Files));
    }

    [Fact]
    public async Task Broadcasts_only_count_pending_people_while_the_organization_and_feature_are_active()
    {
        await using var app = new ApiFactory { ManualDispatch = true, BackgroundJobs = false };
        await app.InitializeAsync();
        await using var db = await CleanupIndexPlanTests.ExplainingContextAsync(app, []);
        var tenant = Guid.NewGuid();
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO platform."Tenants" ("Id","Name","Kind","Status","RegistrationSource")
            VALUES ({tenant},'Panel','Business','Active','Platform');
            INSERT INTO platform."TenantFeatures" ("Id","TenantId","FeatureKey","Enabled","Source","CreatedAtUtc")
            VALUES (gen_random_uuid(),{tenant},'whatsapp',true,'Manual',{Now}),
                   (gen_random_uuid(),{tenant},'whatsapp',true,'Subscription',{Now});
            SET session_replication_role=replica;
            INSERT INTO tenant."WhatsAppBroadcasts" ("TenantId","Id","AudienceKind","CreatedAtUtc","EstimatedCostAmount","EstimatedCostCurrency",
                "Name","Recipients","Status","PausedReason","PausedAtUtc","TemplateId","TemplateName","Variables")
            SELECT {tenant},gen_random_uuid(),'AllAccepting',{Now.AddDays(-40)},0,'ARS','Promo',3,'Paused','ChannelRestricted',paused,gen_random_uuid(),'promo','[]'
            FROM (VALUES ({Now.AddHours(-4)}),({Now.AddDays(-32)})) AS fixtures(paused);
            INSERT INTO tenant."WhatsAppBroadcastRecipients" ("TenantId","Id","BroadcastId","CustomerId","WaId","Status","ChangedAtUtc")
            SELECT "TenantId",gen_random_uuid(),"Id",gen_random_uuid(),'+549110000000'||n,state,{Now}
            FROM tenant."WhatsAppBroadcasts" CROSS JOIN (VALUES (1,'Pending'),(2,'Queued'),(3,'Sent')) AS people(n,state)
            WHERE "TenantId"={tenant};
            SET session_replication_role=origin;
            INSERT INTO dispatch.dispatch_owner(origin) VALUES ('panel');
            INSERT INTO dispatch.dispatch_events(event_id,origin,effect_key,revision,contract,contract_version,queue,payload,tenant_id,inserted_at)
            SELECT gen_random_uuid(),'panel',gen_random_uuid(),1,'whatsapp.trigger-broadcast',1,'whatsapp',
                convert_to(jsonb_build_object('BroadcastId',"Id")::text,'UTF8'),"TenantId",{Now.AddMinutes(-3)}
            FROM tenant."WhatsAppBroadcasts" WHERE "TenantId"={tenant} AND "PausedAtUtc"={Now.AddHours(-4)};
            INSERT INTO dispatch.dispatch_events(event_id,origin,effect_key,revision,contract,contract_version,queue,payload,inserted_at)
            VALUES (gen_random_uuid(),'panel',gen_random_uuid(),1,'whatsapp.recheck-broadcasts',1,'whatsapp','global',{Now.AddMinutes(-3)});
            """, Ct);
        await using var runtime = await RuntimeRoleConnection.OpenAsync(app.RuntimeConnectionString, null, Ct);
        var paused = new Totals(1, 1, 2, Now.AddHours(-4), 1);
        var none = new Totals(0, 0, 0, null, 0);
        await AssertMatchesModuleAsync();
        await db.Database.ExecuteSqlAsync($"""UPDATE platform."TenantFeatures" SET "Enabled"=false WHERE "TenantId"={tenant}""", Ct);
        await AssertMatchesModuleAsync();
        await db.Database.ExecuteSqlAsync($"""UPDATE platform."TenantFeatures" SET "Enabled"=true,"ExpiresAtUtc"={Now} WHERE "TenantId"={tenant}""", Ct);
        await AssertMatchesModuleAsync();
        await db.Database.ExecuteSqlAsync($"""UPDATE platform."TenantFeatures" SET "ExpiresAtUtc"=NULL WHERE "TenantId"={tenant}""", Ct);
        await AssertMatchesModuleAsync();
        await db.Database.ExecuteSqlAsync($"""UPDATE platform."Tenants" SET "Status"='Suspended' WHERE "Id"={tenant}""", Ct);
        await AssertMatchesModuleAsync();
        await db.Database.ExecuteSqlAsync($"""
            UPDATE platform."Tenants" SET "Status"='Active' WHERE "Id"={tenant};
            DELETE FROM platform."TenantFeatures" WHERE "TenantId"={tenant};
            """, Ct);
        await AssertMatchesModuleAsync();
        await db.Database.ExecuteSqlAsync($"""
            UPDATE tenant."WhatsAppBroadcasts" SET "Status"='Sent',"PausedReason"=NULL,"PausedAtUtc"=NULL WHERE "TenantId"={tenant};
            """, Ct);
        Assert.Equal(none, await TotalsAsync(runtime, Broadcasts, defaultEnabled: true));

        async Task AssertMatchesModuleAsync()
        {
            await using var scope = app.Services.CreateAsyncScope();
            var services = scope.ServiceProvider;
            var installed = services.GetRequiredService<IFeatureCatalog>().All.Single(item => item.Key == "whatsapp");
            var expected = await db.Tenants.AsNoTracking()
                .Where(row => row.Id == tenant && row.Status == TenantStatus.Active)
                .WithModule(db, installed, Now).AnyAsync(Ct);
            var window = new StuckWorkWindow(Now, Now.AddDays(-30), 1000, Now.AddMinutes(-2),
                Now.AddMinutes(-5), Now.AddMinutes(-2), Now.AddHours(-1), Now.AddMinutes(-10), Now.AddDays(-1));
            var work = await services.GetRequiredService<IStuckWorkReader>().ReadAsync(window, Ct);
            Assert.Equal(expected, work.Messages.Any(row => row.Contract == "whatsapp.trigger-broadcast"));
            Assert.Single(work.Messages, row => row.Contract == "whatsapp.recheck-broadcasts");

            foreach (var enabled in new[] { false, true })
            {
                var module = new FeatureDefinition("whatsapp", FeatureScope.Both, enabled);
                var visible = await db.Tenants.AsNoTracking()
                    .Where(row => row.Id == tenant && row.Status == TenantStatus.Active)
                    .WithModule(db, module, Now).AnyAsync(Ct);
                Assert.Equal(visible ? paused : none, await TotalsAsync(runtime, Broadcasts, enabled));
            }
        }
    }

    [Fact]
    public async Task A_hundred_thousand_messages_use_the_partial_indexes_in_under_half_a_second_and_cap_the_counts()
    {
        await using var app = new ApiFactory { ManualDispatch = true, BackgroundJobs = false };
        await app.InitializeAsync();
        var plans = new List<string>();
        await using var db = await CleanupIndexPlanTests.ExplainingContextAsync(app, plans);
        await SeedTrafficAsync(db, Now);
        await db.Database.ExecuteSqlAsync($"""
            SET auto_explain.log_nested_statements=on;
            SET ROLE mt_app;
            """, Ct);
        var connection = (NpgsqlConnection)db.Database.GetDbConnection();
        var result = await ReadAsync(connection);
        Assert.Contains(result, item => item.Contract == "signal" && item.Items == 1);
        var turns = Assert.Single(result, item => item.Contract == "assistant.execute-turn");
        Assert.Equal(200, turns.Items);
        Assert.Null(turns.Organizations);
        var row = Assert.Single(result, item => item.Contract == "fast");
        Assert.Equal(1001, row.Items);
        Assert.Equal(100, row.Organizations);
        plans.Clear();
        await using var explain = Query(connection, Work, explain: true);
        var json = Assert.IsType<string>(await explain.ExecuteScalarAsync(Ct));
        using var plan = JsonDocument.Parse(json);
        var duration = plan.RootElement[0].GetProperty("Execution Time").GetDouble();
        TestContext.Current.TestOutputHelper?.WriteLine($"100.000 mensajes, 30.000 turnos terminados y 200 pendientes: {duration} ms.");
        Assert.True(duration < 500, $"Con 100.000 mensajes tardó {duration.ToString(CultureInfo.InvariantCulture)} ms.");
        Assert.Contains(plans, text => text.Contains("ix_stuck_effects", StringComparison.Ordinal));
        Assert.Contains(plans, text => text.Contains("ix_stuck_replacement", StringComparison.Ordinal));
        var notice = Assert.Single(plans, text => text.Contains("ix_stuck_unpublished", StringComparison.Ordinal));
        using var nested = JsonDocument.Parse(notice[notice.IndexOf('{', StringComparison.Ordinal)..]);
        var scans = CleanupIndexPlanTests.Nodes(nested.RootElement.GetProperty("Plan"))
            .Where(node => node.TryGetProperty("Relation Name", out _) && node.GetProperty("Actual Loops").GetDouble() > 0)
            .ToArray();
        Assert.DoesNotContain(scans, node => node.GetProperty("Relation Name").GetString() is "dispatch_events" or "dispatch_effects"
            && node.GetProperty("Node Type").GetString() is "Seq Scan" or "Parallel Seq Scan");
        Assert.Contains(scans, node => node.GetProperty("Relation Name").GetString() == "unclaimed_events");
        Assert.Contains(scans, node => node.TryGetProperty("Index Cond", out var condition)
            && condition.GetString()!.Contains("work_id", StringComparison.Ordinal)
            && condition.GetString()!.Contains("inserted_at >", StringComparison.Ordinal));

        // Los casos de la organización que concentra el 90 % del tráfico, sin recorrer las tablas enteras.
        const string busiest = "00000000-0000-0000-0000-000000000100";
        await db.Database.ExecuteSqlAsync($"SELECT set_config('app.tenant_id',{busiest},false)", Ct);
        plans.Clear();
        await using var cases = new NpgsqlCommand("""
            SELECT count(*) FROM messaging.read_scope_work($1,$2,$2-interval '30 days',$2-interval '2 minutes',$2-interval '5 minutes',
                $2-interval '2 minutes',$3::jsonb,NULL,1000)
            """, connection);
        cases.Parameters.AddWithValue(Guid.Parse(busiest));
        cases.Parameters.AddWithValue(Now);
        cases.Parameters.AddWithValue(Catalog);
        var timer = Stopwatch.StartNew();
        Assert.Equal(903L, await cases.ExecuteScalarAsync(Ct));
        TestContext.Current.TestOutputHelper?.WriteLine($"Casos de la organización con más tráfico: {timer.ElapsedMilliseconds} ms.");
        Assert.True(timer.ElapsedMilliseconds < 500, $"Los casos tardaron {timer.ElapsedMilliseconds} ms.");
        Assert.DoesNotContain(plans.Where(text => text.Contains("dispatch_events", StringComparison.Ordinal)),
            text => Regex.IsMatch(text, "\"Node Type\": \"Seq Scan\"[^{}]*\"Relation Name\": \"dispatch_e(vents|ffects)\""));
    }

    // S1, en un servidor propio. El tiempo de espera es real y no alarga las corridas normales.
    [Fact(Explicit = true)]
    public async Task Panel_reads_under_load_stop_for_ten_minutes_after_the_request()
    {
        await using var app = ApiFactory.WithStatementStatistics();
        await app.InitializeAsync();
        await using var stats = NpgsqlDataSource.Create(new NpgsqlConnectionStringBuilder(app.BootstrapConnectionString)
        {
            Database = app.DatabaseName
        }.ConnectionString);
        await using var setup = stats.CreateCommand("CREATE EXTENSION pg_stat_statements");
        await setup.ExecuteNonQueryAsync(Ct);
        await using var owner = Owner(app);
        await SeedTrafficAsync(owner, app.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime);
        var expected = 3 + (InstalledModules.IsInstalled("Assistant") ? 1 : 0) + (InstalledModules.IsInstalled("WhatsApp") ? 1 : 0);
        // Una primera lectura compila los planes de EF. La segunda mide ambas vistas, incluida su proyección.
        await ReadPanelsAsync(measure: false);
        await ReadPanelsAsync(measure: true);
        var before = await CallsAsync();
        await Task.Delay(TimeSpan.FromMinutes(10), Ct);
        Assert.Equal(before, await CallsAsync());

        async Task ReadPanelsAsync(bool measure)
        {
            await using var scope = app.Services.CreateAsyncScope();
            var jobs = scope.ServiceProvider.GetRequiredService<IPlatformScheduledJobService>();
            var work = scope.ServiceProvider.GetRequiredService<IPlatformStuckWorkService>();
            var start = await CallsAsync();
            var timer = Stopwatch.StartNew();
            var schedule = await jobs.ListAsync(Ct);
            var scheduleTime = timer.Elapsed;
            Assert.NotEmpty(schedule.Value.Jobs);
            var middle = await CallsAsync();
            timer.Restart();
            var summary = await work.ListAsync(Ct);
            var summaryTime = timer.Elapsed;
            var backlog = Assert.Single(summary.Value.Functions, row => row.Key == "other");
            Assert.Equal(1000, backlog.Items);
            Assert.True(backlog.LimitReached);
            Assert.Equal(3L, middle - start);
            Assert.Equal(expected, await CallsAsync() - middle);
            if (!measure) return;
            TestContext.Current.TestOutputHelper?.WriteLine($"Horarios {scheduleTime}, pendientes {summaryTime}.");
            Assert.True(scheduleTime < TimeSpan.FromMilliseconds(500), $"Horarios {scheduleTime}.");
            Assert.True(summaryTime < TimeSpan.FromMilliseconds(500), $"Pendientes {summaryTime}.");
        }

        async Task<long> CallsAsync()
        {
            await using var read = stats.CreateCommand("""
                SELECT coalesce(sum(calls),0)::bigint FROM pg_stat_statements
                WHERE userid='mt_app'::regrole AND toplevel
                  AND dbid=(SELECT oid FROM pg_database WHERE datname=current_database())
                  AND (query LIKE '%read_stuck_%' OR query LIKE '%pg_catalog.pg_locks%hangfire.hash%'
                    OR (query LIKE '%"ScheduledJobRuns"%' AND (query LIKE '%DISTINCT ON%' OR query LIKE '%GROUP BY%'))
                    OR (query LIKE '%GROUP BY%' AND (query LIKE '%"OutboxMessages"%' OR query LIKE '%"AssistantBudgetAlerts"%')))
                """);
            return Assert.IsType<long>(await read.ExecuteScalarAsync(Ct));
        }
    }

    private static async Task SeedTrafficAsync(ApplicationDbContext db, DateTime nowUtc)
    {
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO dispatch.dispatch_owner(origin) VALUES ('panel');
            INSERT INTO dispatch.dispatch_events(event_id,origin,effect_key,revision,contract,contract_version,queue,payload,
                tenant_id,inserted_at,published_at,published_by)
            SELECT gen_random_uuid(),'panel',gen_random_uuid(),1,contract,1,'queue',
                CASE WHEN contract='assistant.execute-turn'
                    THEN convert_to(jsonb_build_object('TurnId',gen_random_uuid())::text,'UTF8') ELSE 'private' END,
                CASE WHEN contract<>'assistant.execute-turn' THEN
                    ('00000000-0000-0000-0000-' || lpad(CASE WHEN n%10<>0 THEN '100' ELSE ((n/10)%99+1)::text END,12,'0'))::uuid END,
                {nowUtc}-age,CASE WHEN done THEN {nowUtc.AddHours(-2)} END,CASE WHEN done THEN 1 END
            FROM (VALUES
                ('fast',1002,false,interval '3 hours'),
                ('signal',1,false,interval '3 hours'),
                ('fast',68797,true,interval '3 hours'),
                ('assistant.execute-turn',200,false,interval '4 hours'),
                ('assistant.execute-turn',30000,true,interval '3 hours')
            ) AS traffic(contract,items,done,age)
            CROSS JOIN LATERAL generate_series(1,items) n;
            INSERT INTO dispatch.dispatch_effects(origin,effect_key,revision,tenant_id,status,resolved_at)
            SELECT origin,effect_key,revision,tenant_id,'done',{nowUtc.AddHours(-1)}
            FROM dispatch.dispatch_events WHERE origin='panel' AND published_at IS NOT NULL;
            ANALYZE dispatch.dispatch_events;
            ANALYZE dispatch.dispatch_effects;
            ANALYZE dispatch.unclaimed_events;
            """, Ct);
    }

    private static ApplicationDbContext Owner(ApiFactory app)
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(app.AdminConnectionString);
        options.UseOpenIddict<Guid>();
        return new ApplicationDbContext(options.Options, new TenantContext());
    }

    private static NpgsqlCommand Query(NpgsqlConnection connection, string sql, bool explain = false, bool defaultEnabled = false)
    {
        var command = new NpgsqlCommand(explain ? "EXPLAIN (ANALYZE, TIMING OFF, FORMAT JSON) " + sql : sql, connection);
        command.Parameters.AddWithValue(Now);
        if (sql == Work) command.Parameters.AddWithValue(Catalog);
        if (sql == Broadcasts) command.Parameters.AddWithValue(defaultEnabled);
        return command;
    }

    private static async Task<List<Problem>> ReadAsync(NpgsqlConnection connection)
    {
        await using var command = Query(connection, Work);
        await using var rows = await command.ExecuteReaderAsync(Ct);
        var result = new List<Problem>();
        while (await rows.ReadAsync(Ct))
            result.Add(new(rows.GetString(0), rows.GetString(1), rows.GetString(2), rows.GetInt32(3),
                rows.IsDBNull(4) ? null : rows.GetInt32(4), rows.GetDateTime(5), rows.GetBoolean(6)));
        return result;
    }

    private static async Task<Totals> TotalsAsync(NpgsqlConnection connection, string sql, bool defaultEnabled = false)
    {
        await using var command = Query(connection, sql, defaultEnabled: defaultEnabled);
        await using var rows = await command.ExecuteReaderAsync(Ct);
        Assert.True(await rows.ReadAsync(Ct));
        var result = new Totals(rows.GetInt32(0), rows.GetInt32(1), rows.IsDBNull(2) ? null : rows.GetInt32(2),
            rows.IsDBNull(3) ? null : rows.GetDateTime(3), rows.GetInt32(4));
        Assert.False(await rows.ReadAsync(Ct));
        return result;
    }

    private sealed record Problem(string Contract, string Queue, string Kind, int Items, int? Organizations, DateTime SinceUtc, bool Older);
    private sealed record Totals(int Items, int Organizations, int? People, DateTime? SinceUtc, int Older);
}

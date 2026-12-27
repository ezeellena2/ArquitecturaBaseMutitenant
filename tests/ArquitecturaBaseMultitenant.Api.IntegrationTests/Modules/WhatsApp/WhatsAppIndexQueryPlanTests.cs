using System.Data.Common;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>
/// KAN-118: comprueba con <c>EXPLAIN (ANALYZE, BUFFERS)</c> como <c>mt_app</c>, con la RLS forzada, que los filtros y conteos
/// de conversaciones sin tomar o asignadas usen <c>IX_WhatsAppChats_Untaken</c> / <c>IX_WhatsAppChats_Assignee</c>, que el
/// filtro de etiquetas de contactos para catálogos quede acotado a la organización por un índice con prefijo
/// <c>TenantId</c> conservando las mayúsculas visibles (KAN-151), y que la migración <c>CONCURRENTLY</c> suba, baje y se
/// recupere de un corte intermedio. Un GIN sobre las etiquetas no sirve acá: con la RLS forzada PostgreSQL usa como
/// condición de índice solo operadores leakproof, y <c>&amp;&amp;</c> no lo es.
/// </summary>
public sealed partial class WhatsAppIndexQueryPlanTests(ITestOutputHelper output)
{
    private const string PreviousMigration = "20261128210643_OutboxRotationIndex";
    private const string CurrentMigration = "20261129182125_WhatsAppChatIndexes";
    private const string UntakenIndex = "IX_WhatsAppChats_Untaken";
    private const string AssigneeIndex = "IX_WhatsAppChats_Assignee";
    private const string TenantCustomerIndexPrefix = "IX_WhatsAppCustomers_TenantId_";
    // Todos los índices de WhatsAppChats empiezan por "TenantId", también los dos de KAN-118, que no lo dicen en el nombre.
    private const string TenantChatIndexPrefix = "IX_WhatsAppChats_";
    private const int AcmeRows = 2_000;
    private const int OtherOrgRows = 18_000;
    private const string RotationIndex = "IX_OutboxMessages_Rotation";
    private const int QueuedRows = 200;
    private const int HistoryRows = 20_000;
    private const int OtherQueueRows = 18_000;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Untaken_assignee_and_tag_queries_use_tenant_bound_indexes_under_rls_and_preserve_tag_casing()
    {
        await using var isolated = new ApiFactory();
        await isolated.InitializeAsync();

        var capture = new SqlCaptureInterceptor();
        using var host = isolated.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddDbContext<ApplicationDbContext>(options => options.AddInterceptors(capture))));
        using var client = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });

        var owner = await AccountJourney.RegisterAsync(host, client, Ct);
        var acmeId = await OrganizationJourney.StageAsync(isolated, owner, "Acme Índices", Ct);
        using var secondClient = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var secondOperator = await AccountJourney.RegisterAsync(host, secondClient, Ct);
        var otherOrgId = await OrganizationJourney.StageAsync(isolated, secondOperator, "Otra Organización", Ct);
        Guid channelId;
        Guid otherChannelId;

        using (var setup = host.Services.CreateScope())
        {
            var services = setup.ServiceProvider;
            await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
            {
                var db = services.GetRequiredService<ApplicationDbContext>();
                var now = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
                var channel = WhatsAppChannel.Connect(
                    acmeId, null, "15550009999", "waba-idx", PhoneNumber.Create("+5491155559999").Value, "Acme",
                    coexistence: false, hasPayment: true, WhatsAppChannelSource.Signup, "America/Argentina/Buenos_Aires", now);
                channel.ProtectSecrets([1, 2, 3], null);
                db.Add(channel);
                var foreignChannel = WhatsAppChannel.Connect(
                    otherOrgId, null, "15550008888", "waba-other", PhoneNumber.Create("+5491155558888").Value, "Otra",
                    coexistence: false, hasPayment: true, WhatsAppChannelSource.Signup, "America/Argentina/Buenos_Aires", now);
                foreignChannel.ProtectSecrets([4, 5, 6], null);
                db.Add(foreignChannel);
                var securityEvents = services.GetRequiredService<ISecurityEventRepository>();
                securityEvents.Add(SecurityEvent.ForTenantFeatures(AuditActorKind.System, Guid.Empty, acmeId, "WhatsApp index fixture", now));
                securityEvents.Add(SecurityEvent.ForTenantFeatures(AuditActorKind.System, Guid.Empty, otherOrgId, "WhatsApp index fixture", now));
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, Ct);

            var dbRead = services.GetRequiredService<ApplicationDbContext>().Set<WhatsAppChannel>().AsNoTracking();
            channelId = await dbRead.Where(channel => channel.OrganizationId == acmeId).Select(channel => channel.Id).SingleAsync(Ct);
            otherChannelId = await dbRead.Where(channel => channel.OrganizationId == otherOrgId).Select(channel => channel.Id).SingleAsync(Ct);
        }

        var mineOperatorId = owner.UserId;
        var otherAssigneeId = secondOperator.UserId;
        await using (var admin = new NpgsqlConnection(isolated.AdminConnectionString))
        {
            await admin.OpenAsync(Ct);
            await SeedVolumeDataAsync(admin, acmeId, channelId, otherOrgId, otherChannelId, mineOperatorId, otherAssigneeId, Ct);
        }

        // 1. Consultas reales de WhatsAppConversationReader y WhatsAppContactReader bajo el alcance de Acme. Se capturan
        // solo las del DbContext de este alcance: los trabajos de fondo del host usan otros y no se mezclan.
        List<CapturedSql> untakenCountReads;
        List<CapturedSql> untakenListReads;
        List<CapturedSql> mineListReads;
        List<CapturedSql> takenByOneReads;
        List<CapturedSql> takenCountReads;
        List<CapturedSql> includedTagReads;
        List<CapturedSql> excludedTagReads;
        List<CapturedSql> combinedTagReads;

        using (var scope = host.Services.CreateScope())
        {
            using var tenantScope = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(acmeId);
            var conversations = scope.ServiceProvider.GetRequiredService<IWhatsAppConversationReader>();
            var contacts = scope.ServiceProvider.GetRequiredService<IWhatsAppContactReader>();
            capture.Watch(scope.ServiceProvider.GetRequiredService<ApplicationDbContext>());

            var untakenCount = await conversations.CountAsync(WhatsAppInbox.Customers, untaken: true, Ct);
            Assert.Equal(50, untakenCount);
            untakenCountReads = capture.TakeSelects("WhatsAppChats");

            var untakenPage = await conversations.ListAsync(
                WhatsAppInbox.Customers,
                new WhatsAppConversationListRequest { State = WhatsAppConversationFilter.Untaken, Page = 1, PageSize = 20 },
                mineOperatorId,
                Ct);
            Assert.Equal(50, untakenPage.TotalCount);
            Assert.Equal(20, untakenPage.Items.Count);
            untakenListReads = TakeListReads(capture);

            var minePage = await conversations.ListAsync(
                WhatsAppInbox.Customers,
                new WhatsAppConversationListRequest { State = WhatsAppConversationFilter.Mine, Page = 1, PageSize = 20 },
                mineOperatorId,
                Ct);
            Assert.Equal(200, minePage.TotalCount);
            Assert.Equal(20, minePage.Items.Count);
            mineListReads = TakeListReads(capture);

            var takenByOne = await conversations.ListTakenCountsAsync(WhatsAppInbox.Customers, [mineOperatorId], Ct);
            Assert.Equal(200, Assert.Single(takenByOne).Value);
            takenByOneReads = capture.TakeSelects("WhatsAppChats");

            var taken = await conversations.ListTakenCountsAsync(WhatsAppInbox.Customers, [mineOperatorId, otherAssigneeId], Ct);
            Assert.Equal(200, taken[mineOperatorId]);
            Assert.Equal(AcmeRows - 250, taken[otherAssigneeId]);
            takenCountReads = capture.TakeSelects("WhatsAppChats");

            var included = await contacts.ListStructuredAsync(
                new StructuredContactQuery(Limit: 200) { Tags = [new StructuredContactTagCondition(["vip"], Include: true)] }, Ct);
            Assert.Equal(50, included.Total);
            Assert.Equal(50, included.Contacts.Count);
            Assert.All(included.Contacts, contact => Assert.Equal(["Feria", "ViP"], contact.Tags));
            includedTagReads = capture.TakeSelects("WhatsAppCustomers");

            var excluded = await contacts.ListStructuredAsync(
                new StructuredContactQuery(Limit: 200) { Tags = [new StructuredContactTagCondition(["GENERAL"], Include: false)] }, Ct);
            Assert.Equal(50, excluded.Total);
            excludedTagReads = capture.TakeSelects("WhatsAppCustomers");

            var combined = await contacts.ListStructuredAsync(
                new StructuredContactQuery(Limit: 200)
                {
                    Tags =
                    [
                        new StructuredContactTagCondition(["vip", "general"], Include: true),
                        new StructuredContactTagCondition(["MINORISTA"], Include: false),
                    ],
                },
                Ct);
            Assert.Equal(50, combined.Total);
            Assert.All(combined.Contacts, contact => Assert.Equal(["Feria", "ViP"], contact.Tags));
            combinedTagReads = capture.TakeSelects("WhatsAppCustomers");
        }

        Assert.NotEmpty(untakenCountReads);
        Assert.NotEmpty(untakenListReads);
        Assert.NotEmpty(mineListReads);
        Assert.NotEmpty(takenByOneReads);
        Assert.NotEmpty(takenCountReads);

        // 2. EXPLAIN (ANALYZE, BUFFERS, FORMAT JSON) conectado como mt_app con app.tenant_id = Acme: la RLS forzada aplica.
        await using var runtime = await RuntimeRoleConnection.OpenAsync(isolated.RuntimeConnectionString, acmeId, Ct);

        foreach (var query in untakenCountReads)
            await AssertPlanUsesIndexAsync(runtime, query, "WhatsAppChats", UntakenIndex, "chats.untaken_count");

        foreach (var query in untakenListReads)
            await AssertPlanUsesIndexAsync(runtime, query, "WhatsAppChats", UntakenIndex, "chats.untaken_list");

        foreach (var query in mineListReads)
            await AssertPlanUsesIndexAsync(runtime, query, "WhatsAppChats", AssigneeIndex, "chats.mine_list");

        // El conteo de tomadas entra por IX_WhatsAppChats_Assignee cuando las personas pedidas tienen una parte de la bandeja
        // (AssigneeUserId = ANY es leakproof). Si tienen casi toda, el costo queda parejo y PostgreSQL puede leerla por
        // otro índice con prefijo ("TenantId", "Inbox") y filtrar: igual de acotado a la organización, sin Seq Scan.
        foreach (var query in takenByOneReads)
            await AssertPlanUsesIndexAsync(runtime, query, "WhatsAppChats", AssigneeIndex, "chats.taken_counts_one");

        foreach (var query in takenCountReads)
            await AssertPlanUsesIndexAsync(runtime, query, "WhatsAppChats", TenantChatIndexPrefix, "chats.taken_counts_most",
                prefixMatch: true);

        // El filtro de etiquetas (EXISTS sobre unnest) no es leakproof y queda como filtro, pero sobre las filas de la
        // organización que trae un índice con prefijo "TenantId", sin Seq Scan por los contactos de las demás.
        await AssertPlanUsesIndexAsync(runtime, Assert.Single(includedTagReads), "WhatsAppCustomers", TenantCustomerIndexPrefix,
            "customers.tags_include", prefixMatch: true);
        await AssertPlanUsesIndexAsync(runtime, Assert.Single(excludedTagReads), "WhatsAppCustomers", TenantCustomerIndexPrefix,
            "customers.tags_exclude", prefixMatch: true);
        await AssertPlanUsesIndexAsync(runtime, Assert.Single(combinedTagReads), "WhatsAppCustomers", TenantCustomerIndexPrefix,
            "customers.tags_combined", prefixMatch: true);
    }

    [Fact]
    public async Task Queued_broadcast_reads_go_through_the_organization_rotation_index_and_skip_other_queues_and_old_recipients()
    {
        await using var isolated = new ApiFactory();
        await isolated.InitializeAsync();

        var capture = new SqlCaptureInterceptor();
        using var host = isolated.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddDbContext<ApplicationDbContext>(options => options.AddInterceptors(capture))));
        using var client = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var owner = await AccountJourney.RegisterAsync(host, client, Ct);
        var acmeId = await OrganizationJourney.StageAsync(isolated, owner, "Acme Cola", Ct);
        using var secondClient = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var secondOwner = await AccountJourney.RegisterAsync(host, secondClient, Ct);
        var otherOrgId = await OrganizationJourney.StageAsync(isolated, secondOwner, "Otra Cola", Ct);
        var broadcastId = Guid.NewGuid();

        await using (var admin = new NpgsqlConnection(isolated.AdminConnectionString))
        {
            await admin.OpenAsync(Ct);
            await SeedBroadcastQueueAsync(admin, acmeId, otherOrgId, broadcastId, Ct);
        }

        // KAN-42: las lecturas de la cola de difusiones de una organización, tal como las arma el lector.
        List<CapturedSql> queuedReads;
        using (var scope = host.Services.CreateScope())
        {
            using var tenantScope = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(acmeId);
            var broadcasts = scope.ServiceProvider.GetRequiredService<IWhatsAppBroadcastReader>();
            capture.Watch(scope.ServiceProvider.GetRequiredService<ApplicationDbContext>());

            Assert.Equal(broadcastId, await broadcasts.FindNextQueuedAsync([], Ct));
            var queued = Assert.Single(await broadcasts.ListQueuedAsync(Ct));
            Assert.Equal((broadcastId, WhatsAppBroadcastStatus.Sending), (queued.BroadcastId, queued.Status));
            // La de cada vuelta con los números sanos: nada frenado ni retenido.
            Assert.Empty(await broadcasts.ListQueuedAsync(Ct, onlyStopped: true));
            queuedReads = capture.TakeSelects("OutboxMessages");
        }

        Assert.NotEmpty(queuedReads);
        await using var runtime = await RuntimeRoleConnection.OpenAsync(isolated.RuntimeConnectionString, acmeId, Ct);
        foreach (var query in queuedReads)
        {
            await AssertPlanUsesIndexAsync(runtime, query, "OutboxMessages", RotationIndex, "broadcasts.queued");
            await AssertIndexBoundToTenantAsync(runtime, query, RotationIndex, "broadcasts.queued");
        }
    }

    [Fact]
    public async Task Concurrent_indexes_go_up_and_down_and_recover_after_an_invalid_index_cut()
    {
        await using var isolated = new ApiFactory { ManualDispatch = true };
        await isolated.InitializeAsync();

        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(isolated.AdminConnectionString);
        options.UseOpenIddict<Guid>();
        await using var context = new ApplicationDbContext(options.Options, new TenantContext());
        var migrator = context.GetService<IMigrator>();

        var initialChatIndexes = await IndexesOfAsync(isolated, "tenant.\"WhatsAppChats\"", Ct);
        Assert.Contains(UntakenIndex, initialChatIndexes.Keys);
        Assert.Contains(AssigneeIndex, initialChatIndexes.Keys);

        await migrator.MigrateAsync(PreviousMigration, Ct);
        var downChatIndexes = await IndexesOfAsync(isolated, "tenant.\"WhatsAppChats\"", Ct);
        Assert.DoesNotContain(UntakenIndex, downChatIndexes.Keys);
        Assert.DoesNotContain(AssigneeIndex, downChatIndexes.Keys);

        // Simula un corte de CREATE INDEX CONCURRENTLY dejando un índice inválido antes de reintentar el bundle.
        await using (var superuser = new NpgsqlConnection(
            new NpgsqlConnectionStringBuilder(isolated.BootstrapConnectionString) { Database = isolated.DatabaseName }.ConnectionString))
        {
            await superuser.OpenAsync(Ct);
            await using var cut = new NpgsqlCommand($"""
                CREATE INDEX "{UntakenIndex}" ON tenant."WhatsAppChats" ("TenantId", "Inbox", "LastMessageAtUtc", "Id")
                    WHERE "AssigneeUserId" IS NULL;
                UPDATE pg_index SET indisvalid = false WHERE indexrelid = 'tenant."{UntakenIndex}"'::regclass;
                """, superuser);
            await cut.ExecuteNonQueryAsync(Ct);
        }

        Assert.DoesNotContain(CurrentMigration, await context.Database.GetAppliedMigrationsAsync(Ct));
        await migrator.MigrateAsync(cancellationToken: Ct);

        Assert.Equal(initialChatIndexes, await IndexesOfAsync(isolated, "tenant.\"WhatsAppChats\"", Ct));
        Assert.False(context.Database.HasPendingModelChanges());
    }

    [Fact]
    public async Task Platform_untaken_index_goes_up_and_down_recovers_and_is_used_by_platform_untaken_count_without_messages_join()
    {
        const string previousPlatformMigration = "20261202125354_AddWhatsAppChannelHealthAndBroadcastPause";
        const string currentPlatformMigration = "20261202202222_PlatformWhatsAppUntakenIndex";
        const string platformUntakenIndex = "IX_PlatformWhatsAppChats_Untaken";

        await using var isolated = ApiFactory.ForSchemaMigration();
        await isolated.InitializeAsync();

        // 1. Subida, bajada y recuperación tras corte dejando índice inválido para IX_PlatformWhatsAppChats_Untaken.
        var dbOptions = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(isolated.AdminConnectionString);
        dbOptions.UseOpenIddict<Guid>();
        await using (var migrationContext = new ApplicationDbContext(dbOptions.Options, new TenantContext()))
        {
            var migrator = migrationContext.GetService<IMigrator>();
            var initialIndexes = await IndexesOfAsync(isolated, "platform.\"PlatformWhatsAppChats\"", Ct);
            Assert.Contains(platformUntakenIndex, initialIndexes.Keys);

            await migrator.MigrateAsync(previousPlatformMigration, Ct);
            var downIndexes = await IndexesOfAsync(isolated, "platform.\"PlatformWhatsAppChats\"", Ct);
            Assert.DoesNotContain(platformUntakenIndex, downIndexes.Keys);

            await using (var superuser = new NpgsqlConnection(
                new NpgsqlConnectionStringBuilder(isolated.BootstrapConnectionString) { Database = isolated.DatabaseName }.ConnectionString))
            {
                await superuser.OpenAsync(Ct);
                await using var cut = new NpgsqlCommand($"""
                    CREATE INDEX "{platformUntakenIndex}" ON platform."PlatformWhatsAppChats" ("LastMessageAtUtc", "Id")
                        WHERE "AssigneeUserId" IS NULL;
                    UPDATE pg_index SET indisvalid = false WHERE indexrelid = 'platform."{platformUntakenIndex}"'::regclass;
                    """, superuser);
                await cut.ExecuteNonQueryAsync(Ct);
            }

            Assert.DoesNotContain(currentPlatformMigration, await migrationContext.Database.GetAppliedMigrationsAsync(Ct));
            await migrator.MigrateAsync(cancellationToken: Ct);

            Assert.Equal(initialIndexes, await IndexesOfAsync(isolated, "platform.\"PlatformWhatsAppChats\"", Ct));
            Assert.False(migrationContext.Database.HasPendingModelChanges());
        }

        // 2. Plan de ejecución de CountAsync(null, untaken: true) y consulta del hilo sin JOIN a identity."WhatsAppMessages".
        var capture = new SqlCaptureInterceptor();
        using var host = isolated.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddDbContext<ApplicationDbContext>(options => options.AddInterceptors(capture))));
        using var client = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var operatorAccount = await AccountJourney.RegisterAsync(host, client, Ct);

        Guid channelId;
        var untakenChatId = new Guid("00000040-0000-0000-0000-000000000001");
        using (var setup = host.Services.CreateScope())
        {
            var services = setup.ServiceProvider;
            await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
            {
                var db = services.GetRequiredService<ApplicationDbContext>();
                var now = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
                var channel = WhatsAppChannel.Connect(
                    null, null, "15550007777", "waba-platform-idx", PhoneNumber.Create("+5491155557777").Value, "Plataforma",
                    coexistence: false, hasPayment: true, WhatsAppChannelSource.Signup, "America/Argentina/Buenos_Aires", now);
                channel.ProtectSecrets([1, 2, 3], null);
                db.Add(channel);
                services.GetRequiredService<ISecurityEventRepository>()
                    .Add(SecurityEvent.ForPlatformSettings(AuditActorKind.System, Guid.Empty, "WhatsApp platform index fixture", now));
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, Ct);

            channelId = await services.GetRequiredService<ApplicationDbContext>().Set<WhatsAppChannel>().AsNoTracking()
                .Where(channel => channel.PhoneNumberId == "15550007777")
                .Select(channel => channel.Id).SingleAsync(Ct);
        }

        await using (var admin = new NpgsqlConnection(isolated.AdminConnectionString))
        {
            await admin.OpenAsync(Ct);
            await using var seed = new NpgsqlCommand("""
                INSERT INTO platform."PlatformWhatsAppChats"
                    ("Id", "ChannelId", "WaId", "AssigneeUserId", "StartedAtUtc", "LastMessageAtUtc", "AwaitingReply")
                SELECT
                    ('00000040-0000-0000-0000-' || lpad(series::text, 12, '0'))::uuid,
                    @channel,
                    '+54911' || lpad(series::text, 8, '0'),
                    CASE WHEN series <= 20 THEN NULL ELSE @assignee END,
                    TIMESTAMPTZ '2026-01-01T00:00:00Z' + make_interval(secs => series),
                    TIMESTAMPTZ '2026-01-02T00:00:00Z' + make_interval(secs => series),
                    true
                FROM generate_series(1, 2000) AS series;
                """, admin);
            seed.Parameters.AddWithValue("channel", channelId);
            seed.Parameters.AddWithValue("assignee", operatorAccount.UserId);
            await seed.ExecuteNonQueryAsync(Ct);

            await using var vacuum = new NpgsqlCommand("""VACUUM ANALYZE platform."PlatformWhatsAppChats";""", admin);
            await vacuum.ExecuteNonQueryAsync(Ct);
        }

        using (var msgSetup = host.Services.CreateScope())
        {
            var services = msgSetup.ServiceProvider;
            await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
            {
                var db = services.GetRequiredService<ApplicationDbContext>();
                var now = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
                db.Add(PlatformWhatsAppChatMessage.Inbound(untakenChatId, "wamid.plat.idx.1", "Hola plataforma", null, now));
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, Ct);
        }

        List<CapturedSql> untakenCountReads;
        List<CapturedSql> threadMessageReads;
        List<CapturedSql> acceptedMessageJoins;
        using (var scope = host.Services.CreateScope())
        {
            var conversations = scope.ServiceProvider.GetRequiredService<IWhatsAppConversationReader>();
            capture.Watch(scope.ServiceProvider.GetRequiredService<ApplicationDbContext>());

            var untakenCount = await conversations.CountAsync(null, untaken: true, Ct);
            Assert.Equal(20, untakenCount);
            untakenCountReads = capture.TakeSelects("PlatformWhatsAppChats");

            var messages = await conversations.ListMessagesAsync(null, untakenChatId,
                new WhatsAppConversationListRequest { Page = 1, PageSize = 20 }, Ct);
            Assert.Single(messages.Items);
            var threadSelects = capture.TakeAllSelects();
            threadMessageReads = [.. threadSelects.Where(query => query.Sql.Contains("PlatformWhatsAppChatMessages", StringComparison.Ordinal))];
            acceptedMessageJoins = [.. threadSelects.Where(query => query.Sql.Contains("\"WhatsAppMessages\"", StringComparison.Ordinal))];
        }

        Assert.Empty(acceptedMessageJoins);
        Assert.NotEmpty(threadMessageReads);
        Assert.All(threadMessageReads, query => Assert.DoesNotContain("WhatsAppMessages", query.Sql, StringComparison.Ordinal));

        await using var runtime = new NpgsqlConnection(isolated.RuntimeConnectionString);
        await runtime.OpenAsync(Ct);
        foreach (var query in untakenCountReads)
            await AssertPlanUsesIndexAsync(runtime, query, "PlatformWhatsAppChats", platformUntakenIndex, "platform.untaken_count");
    }

    private static async Task SeedVolumeDataAsync(
        NpgsqlConnection admin,
        Guid tenantId,
        Guid channelId,
        Guid otherTenantId,
        Guid otherChannelId,
        Guid mineOperatorId,
        Guid otherAssigneeId,
        CancellationToken ct)
    {
        await using var command = new NpgsqlCommand($"""
            ALTER TABLE tenant."WhatsAppCustomers" NO FORCE ROW LEVEL SECURITY;
            ALTER TABLE tenant."WhatsAppChats" NO FORCE ROW LEVEL SECURITY;

            INSERT INTO tenant."WhatsAppCustomers"
                ("TenantId", "Id", "WaId", "Name", "Tags", "Consent", "CreatedAtUtc")
            SELECT
                @tenant,
                ('00000010-0000-0000-0000-' || lpad(series::text, 12, '0'))::uuid,
                '+54911' || lpad(series::text, 8, '0'),
                'Contacto ' || lpad(series::text, 5, '0'),
                CASE WHEN series <= 50 THEN ARRAY['ViP', 'Feria']::text[] ELSE ARRAY['General', 'Minorista']::text[] END,
                'Accepted',
                TIMESTAMPTZ '2026-01-01T00:00:00Z' + make_interval(secs => series)
            FROM generate_series(1, {AcmeRows}) AS series;

            INSERT INTO tenant."WhatsAppCustomers"
                ("TenantId", "Id", "WaId", "Name", "Tags", "Consent", "CreatedAtUtc")
            SELECT
                @otherTenant,
                ('00000030-0000-0000-0000-' || lpad(series::text, 12, '0'))::uuid,
                '+54912' || lpad(series::text, 8, '0'),
                'Ajeno ' || lpad(series::text, 5, '0'),
                ARRAY['General', 'Minorista']::text[],
                'Accepted',
                TIMESTAMPTZ '2026-01-01T00:00:00Z' + make_interval(secs => series)
            FROM generate_series(1, {OtherOrgRows}) AS series;

            INSERT INTO tenant."WhatsAppChats"
                ("TenantId", "Id", "ChannelId", "CustomerId", "WaId", "Inbox", "AssigneeUserId", "StartedAtUtc", "LastMessageAtUtc", "AwaitingReply")
            SELECT
                @tenant,
                ('00000020-0000-0000-0000-' || lpad(series::text, 12, '0'))::uuid,
                @channel,
                ('00000010-0000-0000-0000-' || lpad(series::text, 12, '0'))::uuid,
                '+54911' || lpad(series::text, 8, '0'),
                'Customers',
                CASE
                    WHEN series <= 50 THEN NULL
                    WHEN series <= 250 THEN @mine
                    ELSE @otherAssignee
                END,
                TIMESTAMPTZ '2026-01-01T00:00:00Z' + make_interval(secs => series),
                TIMESTAMPTZ '2026-01-02T00:00:00Z' + make_interval(secs => series),
                false
            FROM generate_series(1, {AcmeRows}) AS series;

            INSERT INTO tenant."WhatsAppChats"
                ("TenantId", "Id", "ChannelId", "CustomerId", "WaId", "Inbox", "AssigneeUserId", "StartedAtUtc", "LastMessageAtUtc", "AwaitingReply")
            SELECT
                @otherTenant,
                ('00000040-0000-0000-0000-' || lpad(series::text, 12, '0'))::uuid,
                @otherChannel,
                ('00000030-0000-0000-0000-' || lpad(series::text, 12, '0'))::uuid,
                '+54912' || lpad(series::text, 8, '0'),
                'Customers',
                @otherAssignee,
                TIMESTAMPTZ '2026-01-01T00:00:00Z' + make_interval(secs => series),
                TIMESTAMPTZ '2026-01-02T00:00:00Z' + make_interval(secs => series),
                false
            FROM generate_series(1, {OtherOrgRows}) AS series;

            ALTER TABLE tenant."WhatsAppCustomers" FORCE ROW LEVEL SECURITY;
            ALTER TABLE tenant."WhatsAppChats" FORCE ROW LEVEL SECURITY;
            """, admin);

        command.Parameters.AddWithValue("tenant", tenantId);
        command.Parameters.AddWithValue("channel", channelId);
        command.Parameters.AddWithValue("otherTenant", otherTenantId);
        command.Parameters.AddWithValue("otherChannel", otherChannelId);
        command.Parameters.AddWithValue("mine", mineOperatorId);
        command.Parameters.AddWithValue("otherAssignee", otherAssigneeId);
        await command.ExecuteNonQueryAsync(ct);

        await using (var vacuumCustomers = new NpgsqlCommand("""VACUUM ANALYZE tenant."WhatsAppCustomers";""", admin))
            await vacuumCustomers.ExecuteNonQueryAsync(ct);
        await using (var vacuumChats = new NpgsqlCommand("""VACUUM ANALYZE tenant."WhatsAppChats";""", admin))
            await vacuumChats.ExecuteNonQueryAsync(ct);
    }

    /// <summary>
    /// La cola de difusiones de Acme (pocos mensajes, con muchos destinatarios viejos cuyo mensaje ya salió) junto a la cola
    /// larga de otra organización: entrar por la cola global o por los destinatarios de Acme recorrería miles de filas.
    /// </summary>
    private static async Task SeedBroadcastQueueAsync(NpgsqlConnection admin, Guid tenantId, Guid otherTenantId, Guid broadcastId,
        CancellationToken ct)
    {
        await using var command = new NpgsqlCommand($"""
            ALTER TABLE tenant."WhatsAppBroadcasts" NO FORCE ROW LEVEL SECURITY;
            ALTER TABLE tenant."WhatsAppBroadcastRecipients" NO FORCE ROW LEVEL SECURITY;

            INSERT INTO tenant."WhatsAppBroadcasts"
                ("TenantId", "Id", "AudienceKind", "CreatedAtUtc", "EstimatedCostAmount", "EstimatedCostCurrency", "Name", "Recipients",
                 "Status", "StartedAtUtc", "TemplateId", "TemplateName", "Variables")
            VALUES (@tenant, @broadcast, 'AllAccepting', TIMESTAMPTZ '2026-01-01T00:00:00Z', 0,
                (SELECT "Code" FROM platform."Currencies" ORDER BY "Code" LIMIT 1), 'Promo cola', {QueuedRows + HistoryRows}, 'Sending',
                TIMESTAMPTZ '2026-01-01T00:00:00Z', @broadcast, 'Promo', '[]');

            INSERT INTO platform."OutboxMessages"
                ("Id", "Attempts", "Channel", "CreatedAtUtc", "EncryptedPayload", "NextAttemptAtUtc", "Priority", "Status", "TenantId")
            SELECT
                ('00000050-0000-0000-0000-' || lpad(series::text, 12, '0'))::uuid, 0, 'whatsapp', TIMESTAMPTZ '2026-01-01T00:00:00Z', 'x',
                TIMESTAMPTZ '2026-01-02T00:00:00Z' + make_interval(secs => series), 1, 'Pending',
                CASE WHEN series <= {QueuedRows} THEN @tenant ELSE @otherTenant END
            FROM generate_series(1, {QueuedRows + OtherQueueRows}) AS series;

            INSERT INTO tenant."WhatsAppBroadcastRecipients"
                ("TenantId", "Id", "BroadcastId", "ChangedAtUtc", "CustomerId", "OutboxMessageId", "SentAtUtc", "Status", "WaId")
            SELECT
                @tenant,
                ('00000060-0000-0000-0000-' || lpad(series::text, 12, '0'))::uuid,
                @broadcast,
                TIMESTAMPTZ '2026-01-01T00:00:00Z',
                ('00000070-0000-0000-0000-' || lpad(series::text, 12, '0'))::uuid,
                CASE WHEN series <= {QueuedRows}
                    THEN ('00000050-0000-0000-0000-' || lpad(series::text, 12, '0'))::uuid
                    ELSE ('00000080-0000-0000-0000-' || lpad(series::text, 12, '0'))::uuid END,
                TIMESTAMPTZ '2026-01-01T00:00:00Z',
                'Sent',
                '+54911' || lpad(series::text, 8, '0')
            FROM generate_series(1, {QueuedRows + HistoryRows}) AS series;

            ALTER TABLE tenant."WhatsAppBroadcasts" FORCE ROW LEVEL SECURITY;
            ALTER TABLE tenant."WhatsAppBroadcastRecipients" FORCE ROW LEVEL SECURITY;
            """, admin);
        command.Parameters.AddWithValue("tenant", tenantId);
        command.Parameters.AddWithValue("otherTenant", otherTenantId);
        command.Parameters.AddWithValue("broadcast", broadcastId);
        await command.ExecuteNonQueryAsync(ct);

        foreach (var table in new[] { "platform.\"OutboxMessages\"", "tenant.\"WhatsAppBroadcasts\"", "tenant.\"WhatsAppBroadcastRecipients\"" })
        {
            await using var vacuum = new NpgsqlCommand($"VACUUM ANALYZE {table};", admin);
            await vacuum.ExecuteNonQueryAsync(ct);
        }
    }

    /// <summary>Que el índice se recorra acotado a la organización (su condición nombra "TenantId"), no entero.</summary>
    private async Task AssertIndexBoundToTenantAsync(NpgsqlConnection runtime, CapturedSql query, string indexName, string label)
    {
        await using var explain = new NpgsqlCommand("EXPLAIN (FORMAT JSON) " + query.Sql, runtime);
        foreach (var (name, value) in query.Parameters)
            explain.Parameters.AddWithValue(name, value);
        var rawJson = (string)(await explain.ExecuteScalarAsync(Ct))!;
        using var document = JsonDocument.Parse(rawJson);
        var conditions = IndexConditions(document.RootElement[0].GetProperty("Plan"), indexName).ToArray();
        output.WriteLine($"[{label}] {indexName}: {string.Join(" | ", conditions)}");
        Assert.NotEmpty(conditions);
        Assert.All(conditions, condition => Assert.Contains("\"TenantId\"", condition, StringComparison.Ordinal));
    }

    private static IEnumerable<string> IndexConditions(JsonElement node, string indexName)
    {
        if (node.TryGetProperty("Index Name", out var index) && string.Equals(index.GetString(), indexName, StringComparison.Ordinal))
            yield return node.TryGetProperty("Index Cond", out var condition) ? condition.GetString() ?? string.Empty : string.Empty;
        if (!node.TryGetProperty("Plans", out var children)) yield break;
        foreach (var child in children.EnumerateArray())
            foreach (var condition in IndexConditions(child, indexName))
                yield return condition;
    }

    private static List<CapturedSql> TakeListReads(SqlCaptureInterceptor capture)
    {
        var reads = capture.TakeSelects("WhatsAppChats");
        var preview = Assert.Single(reads, query => query.Sql.Contains("WhatsAppChatMessages", StringComparison.Ordinal));
        reads.Remove(preview);
        return reads;
    }

    private async Task AssertPlanUsesIndexAsync(
        NpgsqlConnection runtime,
        CapturedSql query,
        string relationName,
        string expectedIndexName,
        string label,
        bool prefixMatch = false,
        Action<JsonElement>? inspectPlan = null)
    {
        await using var explain = new NpgsqlCommand("EXPLAIN (ANALYZE, BUFFERS, FORMAT JSON) " + query.Sql, runtime);
        foreach (var (name, value) in query.Parameters)
            explain.Parameters.AddWithValue(name, value);

        var rawJson = (string)(await explain.ExecuteScalarAsync(Ct))!;
        using var document = JsonDocument.Parse(rawJson);
        var root = document.RootElement[0].GetProperty("Plan");
        output.WriteLine($"[{label}] {string.Join(" | ", Scans(root, relationName))}\nSQL: {query.Sql}\nPLAN: {rawJson}");

        Assert.False(HasSequentialScanOn(root, relationName), $"{label}: usó Seq Scan sobre {relationName}.\n{rawJson}");
        Assert.True(UsesIndex(root, expectedIndexName, prefixMatch), $"{label}: no usó {expectedIndexName}.\n{rawJson}");
        inspectPlan?.Invoke(root);
    }

    /// <summary>Los nodos que leen la tabla, con su índice y las filas que devolvieron, para el resumen de la salida.</summary>
    private static IEnumerable<string> Scans(JsonElement node, string relationName)
    {
        var readsRelation = node.TryGetProperty("Relation Name", out var relation)
            && string.Equals(relation.GetString(), relationName, StringComparison.Ordinal);
        var index = node.TryGetProperty("Index Name", out var name) ? name.GetString() : null;
        if (readsRelation || index is not null)
            yield return $"{node.GetProperty("Node Type").GetString()} {index ?? "-"} rows={node.GetProperty("Actual Rows")}";

        if (!node.TryGetProperty("Plans", out var children)) yield break;
        foreach (var child in children.EnumerateArray())
            foreach (var scan in Scans(child, relationName))
                yield return scan;
    }

    private static bool HasSequentialScanOn(JsonElement node, string relationName) =>
        (node.GetProperty("Node Type").GetString() == "Seq Scan"
            && node.TryGetProperty("Relation Name", out var relation)
            && string.Equals(relation.GetString(), relationName, StringComparison.Ordinal))
        || (node.TryGetProperty("Plans", out var children)
            && children.EnumerateArray().Any(child => HasSequentialScanOn(child, relationName)));

    private static bool UsesIndex(JsonElement node, string indexName, bool prefixMatch) =>
        (node.TryGetProperty("Index Name", out var index)
            && index.GetString() is { } actual
            && (prefixMatch
                ? actual.StartsWith(indexName, StringComparison.Ordinal)
                : string.Equals(actual, indexName, StringComparison.Ordinal)))
        || (node.TryGetProperty("Plans", out var children)
            && children.EnumerateArray().Any(child => UsesIndex(child, indexName, prefixMatch)));

    private static async Task<Dictionary<string, string>> IndexesOfAsync(ApiFactory factory, string regclass, CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(factory.AdminConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new NpgsqlCommand($"""
            SELECT named.relname, entry.indisvalid, pg_get_indexdef(entry.indexrelid)
            FROM pg_index entry
            JOIN pg_class named ON named.oid = entry.indexrelid
            WHERE entry.indrelid = '{regclass}'::regclass
            """, connection);
        var indexes = new Dictionary<string, string>(StringComparer.Ordinal);
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            Assert.True(reader.GetBoolean(1), $"{reader.GetString(0)} quedó inválido.");
            indexes.Add(reader.GetString(0), reader.GetString(2));
        }

        return indexes;
    }

    private sealed record CapturedSql(string Sql, (string Name, object Value)[] Parameters);

    /// <summary>
    /// Guarda los comandos del único <see cref="DbContext"/> que se le indica: el host corre trabajos de fondo con sus propios
    /// contextos y en otros hilos, así que la lista va con un candado y lo de ellos se descarta.
    /// </summary>
    private sealed class SqlCaptureInterceptor : DbCommandInterceptor
    {
        private readonly Lock _gate = new();
        private readonly List<CapturedSql> _commands = [];
        private DbContext? _watched;

        public void Watch(DbContext context)
        {
            lock (_gate)
            {
                _watched = context;
                _commands.Clear();
            }
        }

        /// <summary>Los SELECT capturados que nombran la tabla; vacía la lista para la consulta siguiente.</summary>
        public List<CapturedSql> TakeSelects(string tableName)
        {
            lock (_gate)
            {
                List<CapturedSql> selects = [.. _commands.Where(cmd =>
                    cmd.Sql.TrimStart().StartsWith("SELECT", StringComparison.OrdinalIgnoreCase)
                    && cmd.Sql.Contains(tableName, StringComparison.Ordinal))];
                _commands.Clear();
                return selects;
            }
        }

        /// <summary>Todos los SELECT capturados desde el último vaciado, para filtrarlos por varias tablas sin perder ninguno.</summary>
        public List<CapturedSql> TakeAllSelects()
        {
            lock (_gate)
            {
                List<CapturedSql> selects = [.. _commands.Where(cmd => cmd.Sql.TrimStart().StartsWith("SELECT", StringComparison.OrdinalIgnoreCase))];
                _commands.Clear();
                return selects;
            }
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            lock (_gate)
            {
                if (_watched is not null && ReferenceEquals(eventData.Context, _watched))
                    _commands.Add(new CapturedSql(
                        command.CommandText,
                        [.. command.Parameters.Cast<DbParameter>()
                            .Select(parameter => (parameter.ParameterName, parameter.Value ?? DBNull.Value))]));
            }

            return ValueTask.FromResult(result);
        }
    }
}

using UniqueKeys = ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence.UniqueKeys;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using ArquitecturaBaseMultitenant.Domain.ReferenceData;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;

[Collection(ApiTestGroup.Name)]
public sealed class AssistantPersistenceTests(ApiFactory factory)
{
    [Fact]
    public async Task Activity_upgrade_and_downgrade_preserve_titles_dates_and_scope_with_cascading_cleanup()
    {
        var ct = AssistantTestData.Ct;
        var database = "assistant_activity_" + Guid.CreateVersion7().ToString("N");
        await using (var bootstrap = new NpgsqlConnection(factory.BootstrapConnectionString))
        {
            await bootstrap.OpenAsync(ct);
            await using var create = new NpgsqlCommand($"CREATE DATABASE \"{database}\" OWNER mt_owner LOCALE_PROVIDER icu ICU_LOCALE 'es-AR' TEMPLATE template0", bootstrap);
            await create.ExecuteNonQueryAsync(ct);
        }
        var adminString = new NpgsqlConnectionStringBuilder(factory.AdminConnectionString) { Database = database }.ConnectionString;
        var runtimeString = new NpgsqlConnectionStringBuilder(factory.RuntimeConnectionString) { Database = database }.ConnectionString;
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(adminString);
        options.UseOpenIddict<Guid>();
        await using var context = new ApplicationDbContext(options.Options, new TenantContext());
        var migrator = context.GetService<IMigrator>();
        const string previous = "20261016214625_AssistantPolicyDeadColumns";
        var upgrade = context.Database.GetMigrations().Single(value => value.EndsWith("_AssistantConversationActivities", StringComparison.Ordinal));
        await migrator.MigrateAsync(previous, ct);
        var rows = new List<LegacyConversation>();
        var created = new DateTime(2026, 10, 20, 12, 0, 0, DateTimeKind.Utc);
        await using (var connection = new NpgsqlConnection(adminString))
        {
            await connection.OpenAsync(ct);
            await using var transaction = await connection.BeginTransactionAsync(ct);
            foreach (var access in new[] { Access.Consumer, Access.Business, Access.Platform })
            {
                Guid? tenantId = access == Access.Platform ? null : Guid.CreateVersion7();
                if (tenantId is { } tenant)
                {
                    await using var insertTenant = new NpgsqlCommand("""
                        INSERT INTO platform."Tenants" ("Id", "Name", "Kind", "Status", "RegistrationSource")
                        VALUES (@id, 'Activity migration fixture', @kind, 'Active', 'SelfService')
                        """, connection, transaction);
                    insertTenant.Parameters.AddWithValue("id", tenant);
                    insertTenant.Parameters.AddWithValue("kind", access == Access.Consumer ? "Personal" : "Business");
                    await insertTenant.ExecuteNonQueryAsync(ct);
                }
                await SetActivityScopeAsync(connection, transaction, tenantId);
                foreach (var (title, manual) in new (string? Title, bool Manual)[] { (null, false), ("Automatic", false), ("Manual", true) })
                {
                    var row = new LegacyConversation(Guid.CreateVersion7(), Guid.CreateVersion7(), tenantId, access, title, manual, created, created.AddHours(1));
                    rows.Add(row);
                    var target = tenantId is null ? "platform.\"PlatformAssistantConversations\"" : "tenant.\"AssistantConversations\"";
                    var scopeColumns = tenantId is null ? "" : "\"TenantId\", \"Access\",";
                    var scopeValues = tenantId is null ? "" : "@tenant, @access,";
                    await using var insert = new NpgsqlCommand($"""
                        INSERT INTO {target} ({scopeColumns} "Id", "OwnerUserId", "Title", "IsTitleManual", "IsSaved", "CreatedAtUtc", "LastActivityAtUtc")
                        VALUES ({scopeValues} @id, @owner, @title, @manual, true, @created, @activity)
                        """, connection, transaction);
                    insert.Parameters.AddWithValue("id", row.Id);
                    insert.Parameters.AddWithValue("owner", row.Owner);
                    insert.Parameters.AddWithValue("title", NpgsqlTypes.NpgsqlDbType.Text, (object?)title ?? DBNull.Value);
                    insert.Parameters.AddWithValue("manual", manual);
                    insert.Parameters.AddWithValue("created", created);
                    insert.Parameters.AddWithValue("activity", row.LastActivity);
                    if (tenantId is { } tenantValue)
                    {
                        insert.Parameters.AddWithValue("tenant", tenantValue);
                        insert.Parameters.AddWithValue("access", access.ToString());
                    }
                    await insert.ExecuteNonQueryAsync(ct);
                }
            }
            await transaction.CommitAsync(ct);
        }
        await migrator.MigrateAsync(upgrade, ct);
        await AssertActivityRowsAsync(adminString, rows, split: true);
        await migrator.MigrateAsync(previous, ct);
        await AssertActivityRowsAsync(adminString, rows, split: false);
        await migrator.MigrateAsync(upgrade, ct);
        await AssertActivityRowsAsync(adminString, rows, split: true);
        await using (var runtime = new NpgsqlConnection(runtimeString))
        {
            await runtime.OpenAsync(ct);
            await using (var permissions = new NpgsqlCommand("""
                SELECT count(*) = 2 AND bool_and(
                    has_table_privilege(current_user, format('%I.%I', schemaname, tablename), 'SELECT')
                    AND has_table_privilege(current_user, format('%I.%I', schemaname, tablename), 'INSERT')
                    AND has_table_privilege(current_user, format('%I.%I', schemaname, tablename), 'UPDATE')
                    AND has_table_privilege(current_user, format('%I.%I', schemaname, tablename), 'DELETE'))
                FROM pg_tables WHERE (schemaname, tablename) IN
                    (('tenant', 'AssistantConversationActivities'), ('platform', 'PlatformAssistantConversationActivities'))
                """, runtime))
                Assert.Equal(true, await permissions.ExecuteScalarAsync(ct));
            await using var hidden = new NpgsqlCommand("SELECT count(*) FROM tenant.\"AssistantConversationActivities\"", runtime);
            Assert.Equal(0L, await hidden.ExecuteScalarAsync(ct));
        }
        await using (var connection = new NpgsqlConnection(adminString))
        {
            await connection.OpenAsync(ct);
            await using var transaction = await connection.BeginTransactionAsync(ct);
            foreach (var row in rows)
            {
                await SetActivityScopeAsync(connection, transaction, row.TenantId);
                var conversations = row.TenantId is null ? "platform.\"PlatformAssistantConversations\"" : "tenant.\"AssistantConversations\"";
                var activities = row.TenantId is null ? "platform.\"PlatformAssistantConversationActivities\"" : "tenant.\"AssistantConversationActivities\"";
                await using var delete = new NpgsqlCommand($"DELETE FROM {conversations} WHERE \"Id\"=@id; SELECT count(*) FROM {activities} WHERE \"Id\"=@id", connection, transaction);
                delete.Parameters.AddWithValue("id", row.Id);
                Assert.Equal(0L, await delete.ExecuteScalarAsync(ct));
            }
            await transaction.CommitAsync(ct);
        }
    }

    private static async Task SetActivityScopeAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid? tenantId)
    {
        await using var scope = new NpgsqlCommand("SELECT set_config('app.tenant_id', @scope, true)", connection, transaction);
        scope.Parameters.AddWithValue("scope", tenantId?.ToString("D") ?? string.Empty);
        await scope.ExecuteNonQueryAsync(AssistantTestData.Ct);
    }

    private static async Task AssertActivityRowsAsync(string connectionString, IReadOnlyList<LegacyConversation> rows, bool split)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(AssistantTestData.Ct);
        await using var transaction = await connection.BeginTransactionAsync(AssistantTestData.Ct);
        foreach (var row in rows)
        {
            await SetActivityScopeAsync(connection, transaction, row.TenantId);
            var schema = row.TenantId is null ? "platform" : "tenant";
            var name = row.TenantId is null ? "PlatformAssistantConversation" : "AssistantConversation";
            var join = row.TenantId is null ? "c.\"Id\"=a.\"Id\"" : "c.\"Id\"=a.\"Id\" AND c.\"TenantId\"=a.\"TenantId\"";
            var query = split ? $"""
                SELECT c."Title", a."AutomaticTitle", a."LastActivityAtUtc", c."CreatedAtUtc", c."IsSaved", c."IsTitleManual", a."OwnerUserId", a."Access"
                FROM {schema}."{name}s" c JOIN {schema}."{name}Activities" a ON {join} WHERE c."Id"=@id
                """ : $"""
                SELECT c."Title", NULL::text, c."LastActivityAtUtc", c."CreatedAtUtc", c."IsSaved", c."IsTitleManual", c."OwnerUserId", @access
                FROM {schema}."{name}s" c WHERE c."Id"=@id
                """;
            await using var command = new NpgsqlCommand(query, connection, transaction);
            command.Parameters.AddWithValue("id", row.Id);
            if (!split) command.Parameters.AddWithValue("access", row.Access.ToString());
            await using var reader = await command.ExecuteReaderAsync(AssistantTestData.Ct);
            Assert.True(await reader.ReadAsync(AssistantTestData.Ct));
            Assert.Equal(split && !row.Manual ? null : row.Title, reader.IsDBNull(0) ? null : reader.GetString(0));
            Assert.Equal(split && !row.Manual ? row.Title : null, reader.IsDBNull(1) ? null : reader.GetString(1));
            Assert.Equal(row.LastActivity, reader.GetDateTime(2));
            Assert.Equal(row.Created, reader.GetDateTime(3));
            Assert.True(reader.GetBoolean(4));
            Assert.Equal(row.Manual, reader.GetBoolean(5));
            Assert.Equal(row.Owner, reader.GetGuid(6));
            Assert.Equal(row.Access.ToString(), reader.GetString(7));
            Assert.False(await reader.ReadAsync(AssistantTestData.Ct));
        }
    }

    private sealed record LegacyConversation(Guid Id, Guid Owner, Guid? TenantId, Access Access, string? Title, bool Manual,
        DateTime Created, DateTime LastActivity);

    [Fact]
    public async Task Incremental_title_limit_round_trips_eighty_characters_in_both_storage_sides()
    {
        using var client = AssistantTestData.Client(factory);
        var account = await AccountJourney.RegisterAsync(factory, client, AssistantTestData.Ct);
        var tenantId = await AssistantTestData.ActiveTenantAsync(client);
        var conversation = await AssistantTestData.ConversationAsync(factory, tenantId, account.UserId, Access.Consumer);
        var title = new string('t', 80);
        var platform = PlatformAssistantConversation.Create(account.UserId, factory.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime);
        using (var scope = factory.Services.CreateScope())
        {
            var services = scope.ServiceProvider;
            using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
            var db = services.GetRequiredService<ApplicationDbContext>();
            await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            {
                var row = await db.Set<AssistantConversation>().SingleAsync(value => value.Id == conversation.Id, ct);
                row.Update(title, false, services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime);
                db.Add(platform);
                platform.Update(title, false, services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime);
                return Result.Success();
            }, CommitPolicy.OnSuccess, AssistantTestData.Ct);
        }
        using var reread = factory.Services.CreateScope();
        using var active = reread.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        var context = reread.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Equal(title, (await context.Set<AssistantConversation>().AsNoTracking().SingleAsync(value => value.Id == conversation.Id, AssistantTestData.Ct)).Title);
        Assert.Equal(title, (await context.Set<PlatformAssistantConversation>().AsNoTracking().SingleAsync(value => value.Id == platform.Id, AssistantTestData.Ct)).Title);
    }
    [Fact]
    public async Task Forward_upgrade_preserves_existing_reference_rows_and_installs_runtime_permissions_and_RLS()
    {
        var database = "assistant_upgrade_" + Guid.CreateVersion7().ToString("N");
        await using var bootstrap = new NpgsqlConnection(factory.BootstrapConnectionString);
        await bootstrap.OpenAsync(AssistantTestData.Ct);
        await using (var create = new NpgsqlCommand($"CREATE DATABASE \"{database}\" OWNER mt_owner LOCALE_PROVIDER icu ICU_LOCALE 'es-AR' TEMPLATE template0", bootstrap))
            await create.ExecuteNonQueryAsync(AssistantTestData.Ct);
        var adminString = new NpgsqlConnectionStringBuilder(factory.AdminConnectionString) { Database = database }.ConnectionString;
        var runtimeString = new NpgsqlConnectionStringBuilder(factory.RuntimeConnectionString) { Database = database }.ConnectionString;
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(adminString);
        options.UseOpenIddict<Guid>();
        await using var db = new ApplicationDbContext(options.Options, new TenantContext());
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync("20261008224533_LoginLinks", AssistantTestData.Ct);
        Assert.True(await DatabaseBootstrapExtensions.SeedReferenceDataAsync(adminString, AssistantTestData.Ct));
        var currency = await db.Set<Currency>().AsNoTracking().SingleAsync(value => value.Code == "ARS", AssistantTestData.Ct);
        var currencyCount = await db.Set<Currency>().CountAsync(AssistantTestData.Ct);
        var before = (await db.Database.GetAppliedMigrationsAsync(AssistantTestData.Ct)).ToArray();
        Assert.Equal("20261008224533_LoginLinks", before[^1]);
        await migrator.MigrateAsync("20261010011328_AssistantModule", AssistantTestData.Ct);
        var after = (await db.Database.GetAppliedMigrationsAsync(AssistantTestData.Ct)).ToArray();
        Assert.Equal(before.Length + 1, after.Length);
        Assert.Equal("20261010011328_AssistantModule", after[^1]);
        var preserved = await db.Set<Currency>().AsNoTracking().SingleAsync(value => value.Code == "ARS", AssistantTestData.Ct);
        Assert.Equal(currency.Symbol, preserved.Symbol);
        Assert.Equal(currency.MinorUnits, preserved.MinorUnits);
        Assert.Equal(currencyCount, await db.Set<Currency>().CountAsync(AssistantTestData.Ct));
        await using var runtime = new NpgsqlConnection(runtimeString);
        await runtime.OpenAsync(AssistantTestData.Ct);
        const string grants = """
            SELECT count(*) = 15,
                   bool_and(has_table_privilege(current_user, format('%I.%I', schemaname, tablename), 'SELECT')
                       AND has_table_privilege(current_user, format('%I.%I', schemaname, tablename), 'INSERT')
                       AND has_table_privilege(current_user, format('%I.%I', schemaname, tablename), 'UPDATE')
                       AND has_table_privilege(current_user, format('%I.%I', schemaname, tablename), 'DELETE')),
                   current_user = 'mt_app'
            FROM pg_tables
            WHERE schemaname IN ('tenant', 'platform') AND (tablename LIKE 'Assistant%' OR tablename LIKE 'PlatformAssistant%')
            """;
        await using (var inventory = new NpgsqlCommand(grants, runtime))
        await using (var reader = await inventory.ExecuteReaderAsync(AssistantTestData.Ct))
        {
            Assert.True(await reader.ReadAsync(AssistantTestData.Ct));
            Assert.True(reader.GetBoolean(0)); Assert.True(reader.GetBoolean(1)); Assert.True(reader.GetBoolean(2));
        }
        await using (var forced = new NpgsqlCommand("SELECT count(*) FROM pg_class c JOIN pg_namespace n ON n.oid=c.relnamespace WHERE n.nspname='tenant' AND c.relname LIKE 'Assistant%' AND c.relrowsecurity AND c.relforcerowsecurity", runtime))
            Assert.Equal(6L, await forced.ExecuteScalarAsync(AssistantTestData.Ct));
        var conversation = PlatformAssistantConversation.Create(Guid.CreateVersion7(), factory.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime);
        await using (var insert = new NpgsqlCommand("""
            INSERT INTO platform."PlatformAssistantConversations" ("Id", "OwnerUserId", "IsSaved", "CreatedAtUtc", "LastActivityAtUtc") VALUES (@id, @owner, false, @now, @now);
            SELECT count(*) FROM platform."PlatformAssistantConversations" WHERE "Id"=@id AND "OwnerUserId"=@owner
            """, runtime))
        {
            insert.Parameters.AddWithValue("id", conversation.Id); insert.Parameters.AddWithValue("owner", conversation.OwnerUserId);
            insert.Parameters.AddWithValue("now", conversation.CreatedAtUtc);
            Assert.Equal(1L, await insert.ExecuteScalarAsync(AssistantTestData.Ct));
        }
        await using var admin = new NpgsqlConnection(adminString);
        await admin.OpenAsync(AssistantTestData.Ct);
        await using (var revoke = new NpgsqlCommand("REVOKE UPDATE ON TABLE platform.\"PlatformAssistantConversations\" FROM mt_app", admin))
            await revoke.ExecuteNonQueryAsync(AssistantTestData.Ct);
        await using (var negative = new NpgsqlCommand(grants, runtime))
        await using (var reader = await negative.ExecuteReaderAsync(AssistantTestData.Ct))
        {
            Assert.True(await reader.ReadAsync(AssistantTestData.Ct));
            Assert.True(reader.GetBoolean(0)); Assert.False(reader.GetBoolean(1));
        }
    }
    [Fact]
    public async Task Preparing_personal_access_preserves_the_default_budget_for_organizations()
    {
        await using var isolated = new ApiFactory();
        await isolated.InitializeAsync();
        foreach (var enabled in new[] { true, false })
        {
            await AssistantTestData.PersonalAsync(isolated, enabled);
            using var scope = isolated.Services.CreateScope();
            var settings = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>()
                .Set<AssistantPlatformSettings>().AsNoTracking().SingleAsync(AssistantTestData.Ct);
            Assert.Equal(enabled, settings.PersonalEnabled);
            Assert.Equal(AssistantFeature.DefaultMonthlyOrganizationBudget, settings.MonthlyOrganizationBudget.Amount);
        }
    }

    [Fact]
    public async Task Global_settings_require_security_evidence_without_an_active_tenant()
    {
        using var scope = factory.Services.CreateScope();
        var services = scope.ServiceProvider;
        var db = services.GetRequiredService<ApplicationDbContext>();
        var rejected = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            {
                var row = await db.Set<AssistantPlatformSettings>().SingleOrDefaultAsync(ct);
                if (row is null) db.Add(AssistantPlatformSettings.Create(true, new Money(0m, CurrencyCode.Create(AssistantContractPolicy.BillingCurrency).Value)));
                else db.Entry(row).Property(value => value.PersonalEnabled).CurrentValue = !row.PersonalEnabled;
                return Result.Success();
            }, CommitPolicy.OnSuccess, AssistantTestData.Ct));
        Assert.Contains("matching security event", rejected.Message, StringComparison.Ordinal);
        await AssistantTestData.PersonalAsync(factory, false);
    }

    [Fact]
    public async Task Catalog_provider_and_model_id_are_unique_and_prices_survive_runtime_round_trip()
    {
        var modelId = Guid.CreateVersion7().ToString("N");
        var price = new Money(1.123456m, CurrencyCode.Create(AssistantContractPolicy.BillingCurrency).Value);
        var first = AssistantModelPrice.Create("Anthropic", modelId, "Model fixture", price, price);
        var second = AssistantModelPrice.Create("Anthropic", modelId, "Same model fixture", price, price);
        await SaveModelAsync(first);
        var error = await Assert.ThrowsAsync<UniqueConstraintViolationException>(() => SaveModelAsync(second));
        Assert.Equal(UniqueKeys.AssistantModel, error.ConstraintName);
        using var scope = factory.Services.CreateScope();
        var read = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<AssistantModelPrice>().AsNoTracking()
            .SingleAsync(value => value.Id == first.Id, AssistantTestData.Ct);
        Assert.Equal(price, read.InputPrice);
    }

    private async Task SaveModelAsync(AssistantModelPrice model)
    {
        using var scope = factory.Services.CreateScope();
        var services = scope.ServiceProvider;
        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            services.GetRequiredService<ApplicationDbContext>().Add(model);
            services.GetRequiredService<ISecurityEventRepository>().Add(SecurityEvent.ForPlatformSettings(AuditActorKind.System, Guid.Empty,
                "Assistant catalog fixture", services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime));
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, AssistantTestData.Ct);
    }
    [Fact]
    public void Runtime_design_bootstrap_and_core_models_keep_the_explicit_contributions()
    {
        using var scope = factory.Services.CreateScope();
        using var design = new DesignTimeApplicationDbContextFactory().CreateDbContext([]);
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql("Host=localhost;Database=model");
        options.UseOpenIddict<Guid>();
        using var bootstrap = new ApplicationDbContext(options.Options, new TenantContext());
        var runtime = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        PersistenceModelComparison.AssertEqual(runtime, design);
        PersistenceModelComparison.AssertEqual(runtime, bootstrap);
        using var core = new ApplicationDbContext(options.Options, new TenantContext(), []);
        Assert.Null(core.Model.FindEntityType(typeof(AssistantConversation)));
        Assert.Null(core.Model.FindEntityType(typeof(PlatformAssistantConversation)));
        Assert.Null(core.Model.FindEntityType(typeof(AssistantConversationActivity)));
        Assert.Null(core.Model.FindEntityType(typeof(PlatformAssistantConversationActivity)));
        Assert.Null(core.Model.FindEntityType(typeof(AssistantModelPrice)));
        Assert.Equal("xmin", runtime.Model.FindEntityType(typeof(AssistantConversation))!.FindProperty("Version")!.GetColumnName());
    }

    [Fact]
    public async Task Runtime_rows_survive_restart_are_tenant_stamped_and_all_private_tables_force_RLS()
    {
        using var client = AssistantTestData.Client(factory);
        var account = await AccountJourney.RegisterAsync(factory, client, AssistantTestData.Ct);
        var tenantId = await AssistantTestData.ActiveTenantAsync(client);
        var conversation = await AssistantTestData.ConversationAsync(factory, tenantId, account.UserId, Access.Consumer);
        Assert.Equal(tenantId, conversation.Activity.TenantId);
        Assert.Equal(conversation.Id, conversation.Activity.Id);
        using (var scope = factory.Services.CreateScope())
        {
            var services = scope.ServiceProvider;
            using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
            var context = services.GetRequiredService<ApplicationDbContext>();
            var message = AssistantMessage.Create(conversation.Id, "User", "Complete", "private-sentinel", services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime);
            await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ => { context.Add(message); return Task.FromResult(Result.Success()); }, CommitPolicy.OnSuccess, AssistantTestData.Ct);
            Assert.Equal(tenantId, message.TenantId);
        }
        using (var restart = factory.Services.CreateScope())
        {
            using var tenant = restart.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
            var context = restart.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.Equal("private-sentinel", (await context.Set<AssistantMessage>().SingleAsync(value => value.ConversationId == conversation.Id, AssistantTestData.Ct)).Text);
        }
        await using var runtime = new NpgsqlConnection(factory.RuntimeConnectionString);
        await runtime.OpenAsync(AssistantTestData.Ct);
        await using var command = new NpgsqlCommand("SELECT count(*) FROM tenant.\"AssistantConversations\" WHERE \"Id\" = @id", runtime);
        command.Parameters.AddWithValue("id", conversation.Id);
        Assert.Equal(0L, await command.ExecuteScalarAsync(AssistantTestData.Ct));
        await using var admin = new NpgsqlConnection(factory.AdminConnectionString);
        await admin.OpenAsync(AssistantTestData.Ct);
        await using var policies = new NpgsqlCommand("SELECT c.relname FROM pg_class c JOIN pg_namespace n ON n.oid=c.relnamespace WHERE n.nspname='tenant' AND c.relname LIKE 'Assistant%' AND c.relrowsecurity AND c.relforcerowsecurity", admin);
        // La actividad técnica conserva el mismo aislamiento privado que la conversación, la falla de la clave propia (B13), el
        // de su configuración, y la propuesta de las acciones (ADR 0068 §8) y el reporte guardado (ADR 0074, pilar 2), el de su mensaje.
        // Los agentes y el conocimiento de E23, y el audio y el resultado de documento de E25, también son privados.
        await using var secured = await policies.ExecuteReaderAsync(AssistantTestData.Ct);
        var tables = new List<string>();
        while (await secured.ReadAsync(AssistantTestData.Ct)) tables.Add(secured.GetString(0));
        Assert.Equal(18, tables.Count);
        Assert.Contains("AssistantAudios", tables);
        Assert.Contains("AssistantDocumentWorkResults", tables);
    }
}

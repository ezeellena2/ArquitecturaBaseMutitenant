using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Rls;
using ArquitecturaBaseMultitenant.Infrastructure.Queues;
using ArquitecturaBaseMultitenant.Infrastructure.Scheduling;
using Hangfire;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Persistence;

/// <summary>
/// ADR 0076 §2 y §5 (B2): comprueba que los esquemas de fondo (<c>hangfire</c>, y <c>messaging</c> en B5) sean de
/// <c>mt_owner</c>, queden fuera de <see cref="Schemas.All"/> y del modelo de EF, den a <c>mt_app</c> únicamente permisos
/// DML tabla por tabla y secuencia por secuencia sin abrir <c>pg_default_acl</c>, y registren Hangfire aislado en DI sin
/// tocar estado estático ni levantar su servidor en <c>Testing</c>.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed partial class BackgroundSchemaGrantsTests(ApiFactory factory)
{
    private static readonly string[] CoreMessagingQueueTables =
    [
        "messaging.wolverine_queue_work",
        "messaging.wolverine_queue_work_scheduled",
        "messaging.wolverine_queue_outbox",
        "messaging.wolverine_queue_outbox_scheduled",
        "messaging.wolverine_queue_files",
        "messaging.wolverine_queue_files_scheduled",
    ];

    static partial void ContributeAssistantMessagingTables(List<string> tables);

    static partial void ContributeFormsMessagingTables(List<string> tables);

    static partial void ContributeWhatsAppMessagingTables(List<string> tables);

    [Theory]
    [InlineData(HangfireSchemaInstaller.SchemaName)]
    [InlineData(QueuesRegistration.SchemaName)]
    public async Task Background_schema_is_owned_by_mt_owner_grants_only_dml_to_mt_app_and_stays_outside_ef(string schema)
    {
        var ct = TestContext.Current.CancellationToken;

        Assert.DoesNotContain(schema, Schemas.All, StringComparer.OrdinalIgnoreCase);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var mappedSchemas = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Model.GetEntityTypes()
                .Select(entity => entity.GetSchema())
                .OfType<string>()
                .Distinct(StringComparer.OrdinalIgnoreCase);
            Assert.DoesNotContain(schema, mappedSchemas, StringComparer.OrdinalIgnoreCase);
        }

        await using var admin = new NpgsqlConnection(factory.AdminConnectionString);
        await admin.OpenAsync(ct);

        await using (var schemaCheck = new NpgsqlCommand("""
            SELECT pg_get_userbyid(n.nspowner),
                   has_schema_privilege('mt_app', n.oid, 'USAGE'),
                   has_schema_privilege('mt_app', n.oid, 'CREATE')
            FROM pg_namespace n
            WHERE n.nspname = @schema
            """, admin))
        {
            schemaCheck.Parameters.AddWithValue("schema", schema);
            await using var reader = await schemaCheck.ExecuteReaderAsync(ct);
            Assert.True(await reader.ReadAsync(ct), $"Falta el esquema {schema}.");
            Assert.Equal("mt_owner", reader.GetString(0));
            Assert.True(reader.GetBoolean(1), $"{schema}: falta USAGE para mt_app.");
            Assert.False(reader.GetBoolean(2), $"{schema}: mt_app no debe tener CREATE.");
        }

        var tables = new List<(string Name, string Owner)>();
        await using (var tableQuery = new NpgsqlCommand("""
            SELECT format('%I.%I', n.nspname, c.relname), pg_get_userbyid(c.relowner)
            FROM pg_class c
            JOIN pg_namespace n ON n.oid = c.relnamespace
            WHERE n.nspname = @schema AND c.relkind IN ('r', 'p')
            ORDER BY c.relname
            """, admin))
        {
            tableQuery.Parameters.AddWithValue("schema", schema);
            await using var reader = await tableQuery.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                tables.Add((reader.GetString(0), reader.GetString(1)));
            }
        }

        Assert.NotEmpty(tables);
        if (string.Equals(schema, QueuesRegistration.SchemaName, StringComparison.Ordinal))
        {
            var expectedQueueTables = new List<string>(CoreMessagingQueueTables);
            ContributeAssistantMessagingTables(expectedQueueTables);
            ContributeFormsMessagingTables(expectedQueueTables);
            ContributeWhatsAppMessagingTables(expectedQueueTables);
            var tableNames = tables.Select(entry => entry.Name).ToHashSet(StringComparer.Ordinal);
            foreach (var expectedTable in expectedQueueTables)
            {
                Assert.Contains(expectedTable, tableNames);
            }
        }

        foreach (var (table, owner) in tables)
        {
            Assert.Equal("mt_owner", owner);
            Assert.True(await RuntimeRoleTableGrantsTests.HasPrivilegeAsync(admin, table, "SELECT", ct), $"{table}: falta SELECT.");
            Assert.True(await RuntimeRoleTableGrantsTests.HasPrivilegeAsync(admin, table, "INSERT", ct), $"{table}: falta INSERT.");
            Assert.True(await RuntimeRoleTableGrantsTests.HasPrivilegeAsync(admin, table, "UPDATE", ct), $"{table}: falta UPDATE.");
            Assert.True(await RuntimeRoleTableGrantsTests.HasPrivilegeAsync(admin, table, "DELETE", ct), $"{table}: falta DELETE.");
            Assert.False(await RuntimeRoleTableGrantsTests.HasPrivilegeAsync(admin, table, "TRUNCATE", ct), $"{table}: sobra TRUNCATE.");
            Assert.False(await RuntimeRoleTableGrantsTests.HasPrivilegeAsync(admin, table, "REFERENCES", ct), $"{table}: sobra REFERENCES.");
            Assert.False(await RuntimeRoleTableGrantsTests.HasPrivilegeAsync(admin, table, "TRIGGER", ct), $"{table}: sobra TRIGGER.");
        }

        var sequences = new List<(string Name, string Owner, bool Usage, bool Select, bool Update)>();
        await using (var seqQuery = new NpgsqlCommand("""
            SELECT format('%I.%I', n.nspname, c.relname),
                   pg_get_userbyid(c.relowner),
                   has_sequence_privilege('mt_app', c.oid, 'USAGE'),
                   has_sequence_privilege('mt_app', c.oid, 'SELECT'),
                   has_sequence_privilege('mt_app', c.oid, 'UPDATE')
            FROM pg_class c
            JOIN pg_namespace n ON n.oid = c.relnamespace
            WHERE n.nspname = @schema AND c.relkind = 'S'
            ORDER BY c.relname
            """, admin))
        {
            seqQuery.Parameters.AddWithValue("schema", schema);
            await using var reader = await seqQuery.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                sequences.Add((reader.GetString(0), reader.GetString(1), reader.GetBoolean(2), reader.GetBoolean(3), reader.GetBoolean(4)));
            }
        }

        foreach (var sequence in sequences)
        {
            Assert.Equal("mt_owner", sequence.Owner);
            Assert.True(sequence.Usage, $"{sequence.Name}: falta USAGE.");
            Assert.True(sequence.Select, $"{sequence.Name}: falta SELECT.");
            Assert.True(sequence.Update, $"{sequence.Name}: falta UPDATE.");
        }

        await using var defaultAcl = new NpgsqlCommand("SELECT count(*) FROM pg_default_acl", admin);
        Assert.Equal(0L, (long)(await defaultAcl.ExecuteScalarAsync(ct))!);
    }

    [Fact]
    public async Task Runtime_role_accepts_retired_wolverine_tables_but_requires_routing_permissions()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var app = new ApiFactory { BackgroundJobs = false, ManualDispatch = true };
        await app.InitializeAsync();
        await using var admin = new NpgsqlConnection(app.AdminConnectionString);
        await admin.OpenAsync(ct);
        var script = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "despliegue", "retirar-wolverine-local.sql"), ct);
        await using var retire = new NpgsqlCommand(script, admin);
        await retire.ExecuteNonQueryAsync(ct);

        await RuntimeRoleValidator.ValidateAsync(app.RuntimeConnectionString, ct);

        await using var revoke = new NpgsqlCommand(
            "REVOKE EXECUTE ON FUNCTION messaging.route_message(text,text,uuid,bytea,interval) FROM mt_app", admin);
        await revoke.ExecuteNonQueryAsync(ct);
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            RuntimeRoleValidator.ValidateAsync(app.RuntimeConnectionString, ct));
        Assert.Contains("background_schema_grants", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Hangfire_storage_comes_from_di_without_global_current_or_server_in_testing()
    {
        var firstStorage = factory.Services.GetRequiredService<JobStorage>();
        var recurringManager = factory.Services.GetRequiredService<IRecurringJobManager>();
        Assert.NotNull(firstStorage);
        Assert.NotNull(recurringManager);

        var hostedServices = factory.Services.GetServices<IHostedService>();
        Assert.DoesNotContain(hostedServices, service =>
            service.GetType().FullName?.StartsWith("Hangfire.", StringComparison.Ordinal) == true);

        await using var secondHost = factory.WithWebHostBuilder(static _ => { });
        var secondStorage = secondHost.Services.GetRequiredService<JobStorage>();
        Assert.NotSame(firstStorage, secondStorage);

        var currentGetter = typeof(JobStorage).GetProperty("Current")!.GetMethod!;
        var error = Assert.Throws<System.Reflection.TargetInvocationException>(() => currentGetter.Invoke(null, null));
        Assert.IsType<InvalidOperationException>(error.InnerException);
    }

    [Fact]
    public async Task Hangfire_installer_requires_mt_owner_and_is_idempotent()
    {
        var ct = TestContext.Current.CancellationToken;

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            HangfireSchemaInstaller.InstallAsync(factory.RuntimeConnectionString, ct));

        await HangfireSchemaInstaller.InstallAsync(factory.AdminConnectionString, ct);
        await RuntimeRoleValidator.ValidateAsync(factory.RuntimeConnectionString, ct);
    }
}

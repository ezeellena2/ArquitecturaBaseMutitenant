using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

public sealed partial class FormCatalogsMigrationTests
{
    private const string RestoreCreate = """
        INSERT INTO tenant."FormCatalogs" ("TenantId", "Id", "Name", "Source", "ValueType", "IsActive", "CreatedAtUtc")
        VALUES (@tenant, @id, 'Lista', 'Manual', 'Text', true, now()) RETURNING 1;
        """;
    private const string RestoreBirths = """SELECT count(*) FROM tenant."FormCatalogHistoryKeys" WHERE NOT "IsOption" AND "ReferenceId" = @id""";

    // Dos bases distintas de Testcontainers. Se prueba el historial de catálogos con opciones vivas, un formulario y una sugerencia.
    // La asignación, el mantenimiento, el drenaje y la reanudación de una organización son de E10-H.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Restoring_history_after_an_interruption_preserves_unknown_births_and_deleted_option_owners(bool withSuggestion)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var source = ApiFactory.ForSchemaMigration();
        await using var destination = ApiFactory.ForSchemaMigration();
        await source.InitializeAsync();
        await destination.InitializeAsync();
        Assert.NotEqual(source.DatabaseName, destination.DatabaseName);
        var tenant = Guid.CreateVersion7();
        var neighbor = Guid.CreateVersion7();
        var bystander = Guid.CreateVersion7();
        var legacy = Guid.CreateVersion7();
        var live = Guid.CreateVersion7();
        var option = Guid.CreateVersion7();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(source.AdminConnectionString);
        options.UseOpenIddict<Guid>();
        await using var db = new ApplicationDbContext(options.Options, new NoTenant());
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync(BeforeHistory, ct);

        const string register = """
            INSERT INTO platform."Tenants" ("Id", "Name", "Kind", "Status", "RegistrationSource")
            VALUES (@tenant, 'Organización de prueba', 'Business', 'Active', 'Platform') RETURNING 1;
            """;
        foreach (var factory in new[] { source, destination })
        {
            await InTenantAsync(factory, tenant, register, legacy, ct);
            await InTenantAsync(factory, neighbor, register, legacy, ct);
        }
        await InTenantAsync(destination, bystander, register, legacy, ct);

        await InTenantAsync(source, tenant, RestoreCreate, legacy, ct);
        await migrator.MigrateAsync(cancellationToken: ct);
        // El vecino utiliza el mismo identificador, pero su alta sí tiene cobertura.
        foreach (var factory in new[] { source, destination })
            await InTenantAsync(factory, neighbor, RestoreCreate, legacy, ct);
        await SeedLiveCatalogAndFormAsync(source, tenant, live, ct);
        var unused = Guid.CreateVersion7();
        if (withSuggestion)
        {
            await InTenantAsync(source, tenant, RestoreCreate, unused, ct);
            Assert.Equal(1L, await RuntimeAsync(source, tenant, Continuous, unused, false, ct));
            await SeedRetiredOptionAsync(source, tenant, option, ct);
        }
        const string suggestion = """
            SELECT count(*) FROM tenant."FormCatalogUses" u JOIN tenant."FormCatalogs" c
              ON (c."TenantId", c."Id") = (u."TenantId", u."CatalogId")
            WHERE c."Name" = 'Retirada' AND c."Id" = tenant.form_option_catalog(@tenant, @id)
            """;
        Assert.Equal(withSuggestion ? 1L : 0L, await InTenantAsync(source, tenant, suggestion, option, ct));
        Assert.Equal(1L, await InTenantAsync(source, tenant, HistoryCount, live, ct));

        Assert.Equal(1L, await InTenantAsync(source, tenant, """
            SELECT count(*) FROM tenant."FormCatalogs" WHERE "Id" = @id AND "OptionCount" = 2 AND "ActiveOptionCount" = 1
                AND "FieldOptionCounts" = '{"color":2,"zona":1}'
            """, live, ct));
        var expected = await CatalogImageAsync(source, tenant, ct);
        var untouched = await CatalogImageAsync(destination, neighbor, ct);
        var empty = await CatalogImageAsync(destination, tenant, ct);
        var wrongScope = await Assert.ThrowsAsync<PostgresException>(() =>
            RestoreImageAsync(destination, neighbor, expected, interrupt: false, whileOpen: null, ct));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, wrongScope.SqlState);
        await RestoreImageAsync(destination, tenant, expected, interrupt: true, whileOpen: null, ct);
        Assert.Equal(empty, await CatalogImageAsync(destination, tenant, ct));

        // Mientras la restauración sigue abierta, otra organización crea catálogos sin esperar un bloqueo de tabla y
        // conserva su alta, aunque la API intente activar el modo de restauración.
        var concurrent = Guid.CreateVersion7();
        var hostile = Guid.CreateVersion7();
        await RestoreImageAsync(destination, tenant, expected, interrupt: false, async () =>
        {
            Assert.Equal(1L, await RuntimeAsync(destination, bystander, RestoreCreate, concurrent, restoreMode: false, ct));
            Assert.Equal(1L, await RuntimeAsync(destination, bystander, RestoreCreate, hostile, restoreMode: true, ct));
        }, ct);
        Assert.Equal(1L, await InTenantAsync(destination, bystander, RestoreBirths, concurrent, ct));
        Assert.Equal(1L, await InTenantAsync(destination, bystander, RestoreBirths, hostile, ct));

        Assert.Equal(expected, await CatalogImageAsync(destination, tenant, ct));
        Assert.Equal(untouched, await CatalogImageAsync(destination, neighbor, ct));
        Assert.Equal(withSuggestion ? 1L : 0L, await InTenantAsync(destination, tenant, suggestion, option, ct));
        Assert.Equal(0L, await InTenantAsync(destination, neighbor, suggestion, option, ct));
        Assert.Equal(0L, await InTenantAsync(destination, tenant, RestoreBirths, legacy, ct));
        Assert.Equal(0L, await InTenantAsync(destination, tenant, HistoryCount, legacy, ct));
        Assert.Equal(1L, await InTenantAsync(destination, tenant, HistoryCount, live, ct));
        if (withSuggestion)
        {
            Assert.Equal(0L, await InTenantAsync(destination, tenant, HistoryCount, unused, ct));
            Assert.Equal(0L, await RuntimeAsync(destination, tenant, Continuous, unused, false, ct));
            var copied = await Assert.ThrowsAsync<PostgresException>(() => RuntimeAsync(destination, tenant, DeleteCatalog, unused, false, ct));
            Assert.Equal(PostgresErrorCodes.CheckViolation, copied.SqlState);
        }
        var denied = await Assert.ThrowsAsync<PostgresException>(() => InTenantAsync(destination, tenant, DeleteCatalog, legacy, ct));
        Assert.Equal(PostgresErrorCodes.CheckViolation, denied.SqlState);
        var used = await Assert.ThrowsAsync<PostgresException>(() => InTenantAsync(destination, tenant, DeleteCatalog, live, ct));
        Assert.Equal(PostgresErrorCodes.CheckViolation, used.SqlState);

        // El modo es local de la transacción: el alta siguiente vuelve a capturarse.
        var fresh = Guid.CreateVersion7();
        await InTenantAsync(destination, tenant, RestoreCreate, fresh, ct);
        Assert.Equal(1L, await InTenantAsync(destination, tenant, RestoreBirths, fresh, ct));
        Assert.Equal(expected, await CatalogImageAsync(source, tenant, ct));
    }

    // El modo de restauración solo omite el alta. Una opción retirada conserva su dueño aunque el modo esté activo.
    [Fact]
    public async Task Restore_mode_never_hides_the_owner_of_a_retired_option()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var isolated = ApiFactory.ForSchemaMigration();
        await isolated.InitializeAsync();
        var tenant = Guid.CreateVersion7();
        var catalog = Guid.CreateVersion7();
        var choice = Guid.CreateVersion7();
        await InTenantAsync(isolated, tenant, """
            INSERT INTO platform."Tenants" ("Id", "Name", "Kind", "Status", "RegistrationSource")
            VALUES (@tenant, 'Organización de prueba', 'Business', 'Active', 'Platform') RETURNING 1;
            """, catalog, ct);
        await using var connection = new NpgsqlConnection(isolated.AdminConnectionString);
        await connection.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await using var retire = new NpgsqlCommand("""
            SELECT set_config('app.tenant_id', @org, true);
            SELECT set_config('app.catalog_history_restore', 'on', true);
            INSERT INTO tenant."FormCatalogs" ("TenantId", "Id", "Name", "Source", "ValueType", "IsActive", "CreatedAtUtc")
            VALUES (@tenant, @catalog, 'Restaurada', 'Manual', 'Text', true, now());
            INSERT INTO tenant."FormCatalogItems" ("TenantId", "Id", "CatalogId", "Position", "Code", "CodeNormalized", "Text", "IsActive", "ValueType", "CreatedAtUtc")
            VALUES (@tenant, @choice, @catalog, 0, 'A', 'A', 'Norte', true, 'Text', now());
            DELETE FROM tenant."FormCatalogItems" WHERE "TenantId" = @tenant AND "Id" = @choice;
            """, connection, transaction);
        retire.Parameters.AddWithValue("org", tenant.ToString());
        retire.Parameters.AddWithValue("tenant", tenant);
        retire.Parameters.AddWithValue("catalog", catalog);
        retire.Parameters.AddWithValue("choice", choice);
        await retire.ExecuteNonQueryAsync(ct);
        await transaction.CommitAsync(ct);

        Assert.Equal(0L, await InTenantAsync(isolated, tenant, RestoreBirths, catalog, ct));
        Assert.Equal(1L, await InTenantAsync(isolated, tenant, """
            SELECT count(*) FROM tenant."FormCatalogHistoryKeys" WHERE "IsOption" AND "ReferenceId" = @id AND "CatalogId" = tenant.form_option_catalog(@tenant, @id)
            """, choice, ct));
        var blocked = await Assert.ThrowsAsync<PostgresException>(() => InTenantAsync(isolated, tenant, DeleteCatalog, catalog, ct));
        Assert.Equal(PostgresErrorCodes.CheckViolation, blocked.SqlState);
    }

    private static async Task SeedLiveCatalogAndFormAsync(ApiFactory source, Guid tenant, Guid live, CancellationToken ct)
    {
        Assert.Equal(1L, await InTenantAsync(source, tenant, """
            INSERT INTO tenant."FormCatalogs" ("TenantId", "Id", "Name", "Source", "ValueType", "IsActive", "CreatedAtUtc")
            VALUES (@tenant, @id, 'Viva', 'Manual', 'Text', true, now());
            INSERT INTO tenant."FormCatalogItems" ("TenantId", "Id", "CatalogId", "Position", "Code", "CodeNormalized", "Text", "IsActive", "ValueType", "FieldValuesJson", "CreatedAtUtc")
            VALUES (@tenant, gen_random_uuid(), @id, 0, 'C', 'C', 'Centro', true, 'Text', '{"color":"rojo","zona":""}', now()),
                   (@tenant, gen_random_uuid(), @id, 1, 'S', 'S', 'Sur', false, 'Text', '{"color":"azul","zona":"sur"}', now());
            INSERT INTO tenant."FormDefinitions" ("TenantId", "Id", "CreatedAtUtc", "Name", "Prefix", "Audience", "Draft")
            VALUES (@tenant, gen_random_uuid(), now(), 'Origen', 'ORI', 'Both',
                jsonb_build_object('questions', jsonb_build_array(jsonb_build_object('catalogId', @id::uuid)))) RETURNING 1;
            """, live, ct, useLastResult: true));
    }

    private static async Task SeedRetiredOptionAsync(ApiFactory source, Guid tenant, Guid option, CancellationToken ct)
    {
        const string retired = """
            INSERT INTO tenant."FormCatalogs" ("TenantId", "Id", "Name", "Source", "ValueType", "IsActive", "CreatedAtUtc")
            VALUES (@tenant, gen_random_uuid(), 'Retirada', 'Manual', 'Text', true, now());
            INSERT INTO tenant."FormCatalogItems" ("TenantId", "Id", "CatalogId", "Position", "Code", "CodeNormalized", "Text", "IsActive", "ValueType", "CreatedAtUtc")
            SELECT @tenant, @id, "Id", 0, 'A', 'A', 'Norte', true, 'Text', now() FROM tenant."FormCatalogs"
            WHERE "TenantId" = @tenant AND "Name" = 'Retirada';
            DELETE FROM tenant."FormCatalogItems" WHERE "TenantId" = @tenant AND "Id" = @id RETURNING 1;
            """;
        Assert.Equal(1L, await InTenantAsync(source, tenant, retired, option, ct));
        await InTenantAsync(source, tenant, LegacySuggestion.Replace("@option", "@id", StringComparison.Ordinal) + " RETURNING 1", option, ct);
    }

    // Comparar la imagen completa bajo RLS, incluidos los contadores que se reconstruyen al reponer las opciones.
    private static async Task<string> CatalogImageAsync(ApiFactory factory, Guid tenant, CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(factory.RuntimeConnectionString);
        await connection.OpenAsync(ct);
        await using var scope = new NpgsqlCommand("SELECT set_config('app.tenant_id', @org, false)", connection);
        scope.Parameters.AddWithValue("org", tenant.ToString());
        await scope.ExecuteNonQueryAsync(ct);
        await using var read = new NpgsqlCommand("""
            SELECT jsonb_build_object(
                'catalogs', (SELECT coalesce(jsonb_agg(c ORDER BY "Id"), '[]'::jsonb) FROM tenant."FormCatalogs" c),
                'items', (SELECT coalesce(jsonb_agg(i ORDER BY "Id"), '[]'::jsonb) FROM tenant."FormCatalogItems" i),
                'keys', (SELECT coalesce(jsonb_agg(k ORDER BY "IsOption", "ReferenceId"), '[]'::jsonb) FROM tenant."FormCatalogHistoryKeys" k),
                'uses', (SELECT coalesce(jsonb_agg(u ORDER BY "CatalogId"), '[]'::jsonb) FROM tenant."FormCatalogUses" u),
                'forms', (SELECT coalesce(jsonb_agg(d ORDER BY "Id"), '[]'::jsonb) FROM tenant."FormDefinitions" d),
                'suggestions', (SELECT coalesce(jsonb_agg(s ORDER BY "Id"), '[]'::jsonb) FROM tenant."FormSuggestionSets" s))::text
            """, connection);
        return Assert.IsType<string>(await read.ExecuteScalarAsync(ct));
    }

    private static async Task<long> RuntimeAsync(ApiFactory factory, Guid tenant, string sql, Guid id, bool restoreMode, CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(factory.RuntimeConnectionString);
        await connection.OpenAsync(ct);
        await using var scope = new NpgsqlCommand("""
            SET statement_timeout = '3s';
            SELECT set_config('app.tenant_id', @org, false);
            SELECT set_config('app.catalog_history_restore', @mode, false);
            """, connection);
        scope.Parameters.AddWithValue("org", tenant.ToString());
        scope.Parameters.AddWithValue("mode", restoreMode ? "on" : "off");
        await scope.ExecuteNonQueryAsync(ct);
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue("id", id);
        command.Parameters.AddWithValue("tenant", tenant);
        return Convert.ToInt64(await command.ExecuteScalarAsync(ct), System.Globalization.CultureInfo.InvariantCulture);
    }

    // La restauración entra a la organización y activa el modo solo dentro de su transacción. No suspende triggers,
    // RLS ni restricciones, y no bloquea la tabla. El orden respeta los triggers: el catálogo antes que sus claves,
    // las claves antes que las marcas, y las marcas antes que los formularios que las vuelven a calcular.
    private static async Task RestoreImageAsync(ApiFactory target, Guid tenant, string image, bool interrupt, Func<Task>? whileOpen,
        CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(target.AdminConnectionString);
        await connection.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await using var catalogs = new NpgsqlCommand("""
            SET LOCAL lock_timeout = '5s';
            SELECT set_config('app.tenant_id', @org, true);
            SELECT set_config('app.catalog_history_restore', 'on', true);
            -- Los triggers suman cada opción repuesta. Partir de los totales del origen las contaría dos veces.
            INSERT INTO tenant."FormCatalogs"
            SELECT restored.*
            FROM jsonb_array_elements(@image::jsonb -> 'catalogs') AS snapshot(row_data)
            CROSS JOIN LATERAL jsonb_populate_record(NULL::tenant."FormCatalogs",
                row_data || '{"OptionCount":0,"ActiveOptionCount":0,"FieldOptionCounts":{}}'::jsonb) AS restored;
            INSERT INTO tenant."FormCatalogItems" SELECT * FROM jsonb_populate_recordset(NULL::tenant."FormCatalogItems", @image::jsonb -> 'items');
            """, connection, transaction);
        catalogs.Parameters.AddWithValue("org", tenant.ToString());
        catalogs.Parameters.AddWithValue("image", image);
        await catalogs.ExecuteNonQueryAsync(ct);
        if (whileOpen is not null) await whileOpen();
        if (interrupt)
        {
            await transaction.RollbackAsync(ct);
            return;
        }

        await using var history = new NpgsqlCommand("""
            INSERT INTO tenant."FormCatalogHistoryKeys" SELECT * FROM jsonb_populate_recordset(NULL::tenant."FormCatalogHistoryKeys", @image::jsonb -> 'keys');
            INSERT INTO tenant."FormCatalogUses" SELECT * FROM jsonb_populate_recordset(NULL::tenant."FormCatalogUses", @image::jsonb -> 'uses');
            INSERT INTO tenant."FormDefinitions" SELECT * FROM jsonb_populate_recordset(NULL::tenant."FormDefinitions", @image::jsonb -> 'forms');
            INSERT INTO tenant."FormSuggestionSets" SELECT * FROM jsonb_populate_recordset(NULL::tenant."FormSuggestionSets", @image::jsonb -> 'suggestions');
            """, connection, transaction);
        history.Parameters.AddWithValue("image", image);
        await history.ExecuteNonQueryAsync(ct);
        await transaction.CommitAsync(ct);
    }
}

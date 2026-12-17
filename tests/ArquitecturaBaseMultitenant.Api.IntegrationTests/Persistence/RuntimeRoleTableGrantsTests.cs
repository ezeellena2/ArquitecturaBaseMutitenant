using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Domain.ReferenceData;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Persistence;

/// <summary>
/// La base no tiene privilegios por defecto: cada migración que crea una tabla le da su <c>GRANT</c> a <c>mt_app</c>, el rol con
/// el que corre la Api. Si falta, la Api responde 500 con «permission denied» (42501) en cuanto lee la tabla, como pasó con
/// <c>tenant."AssistantProposals"</c>. Este test recorre todas las tablas que mapea el modelo, ya migradas, y pide al menos
/// <c>SELECT</c>: algunas son de solo lectura para la Api, porque las escriben funciones <c>SECURITY DEFINER</c>. Comprueba
/// también que las tablas globales de referencia no admitan <c>DELETE</c>, que el historial de auditoría no admita
/// <c>UPDATE</c> ni <c>DELETE</c> y que no existan privilegios por defecto abiertos para <c>mt_app</c>.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class RuntimeRoleTableGrantsTests(ApiFactory factory)
{
    /// <summary>Tablas que la Api nunca toca: solo las leen y escriben funciones <c>SECURITY DEFINER</c>.</summary>
    private static readonly string[] OnlyThroughFunctions =
    [
        // La proyección del rol de acceso de cada miembro (20261007135517_MemberAccessRoleProjection), con REVOKE ALL a mt_app.
        "identity.MemberAccessRoles",
    ];

    /// <summary>
    /// Append-only solo por permisos, sin el trigger: <c>mt_app</c> tiene <c>SELECT</c> e <c>INSERT</c> desde
    /// <c>IdentityRlsAndGrants</c>.
    /// </summary>
    private const string SecurityEvents = "platform.\"SecurityEvents\"";

    [Fact]
    public async Task Runtime_role_can_read_every_table_the_model_maps()
    {
        var ct = TestContext.Current.CancellationToken;
        string[] tables;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            tables = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Model.GetEntityTypes()
                .Where(entity => entity.GetTableName() is not null && entity.GetViewName() is null && entity.GetSqlQuery() is null)
                .Select(entity => $"{entity.GetSchema() ?? "public"}.{entity.GetTableName()}")
                .Except(OnlyThroughFunctions, StringComparer.Ordinal)
                .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        }
        Assert.NotEmpty(tables);

        await using var admin = new NpgsqlConnection(factory.AdminConnectionString);
        await admin.OpenAsync(ct);
        await using var command = new NpgsqlCommand("""
            SELECT name
            FROM unnest(@tables) AS name
            WHERE to_regclass(format('%I.%I', split_part(name, '.', 1), split_part(name, '.', 2))) IS NULL
               OR NOT has_table_privilege('mt_app', format('%I.%I', split_part(name, '.', 1), split_part(name, '.', 2)), 'SELECT')
            ORDER BY name
            """, admin);
        command.Parameters.AddWithValue("tables", tables);
        var missing = new List<string>();
        await using (var reader = await command.ExecuteReaderAsync(ct))
        {
            while (await reader.ReadAsync(ct)) missing.Add(reader.GetString(0));
        }

        Assert.True(missing.Count == 0, $"Sin tabla o sin GRANT SELECT a mt_app: {string.Join(", ", missing)}");
    }

    [Fact]
    public async Task Runtime_role_cannot_delete_reference_catalogs_or_modify_append_only_audit_tables_and_has_no_default_privileges()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var admin = new NpgsqlConnection(factory.AdminConnectionString);
        await admin.OpenAsync(ct);

        string[] catalogs;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            catalogs = ReferenceCatalogTables(scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Model);
        }
        Assert.Contains("platform.\"Countries\"", catalogs);
        var appendOnly = await AppendOnlyTablesAsync(admin, ct);
        Assert.Contains("tenant.\"AuditEntries\"", appendOnly);

        // Los catálogos globales de referencia conservan SELECT/INSERT/UPDATE para ReferenceDataSeeder (ADR 0052), nunca DELETE.
        foreach (var table in catalogs)
        {
            Assert.True(await HasPrivilegeAsync(admin, table, "SELECT", ct), $"{table}: falta SELECT para mt_app.");
            Assert.True(await HasPrivilegeAsync(admin, table, "INSERT", ct), $"{table}: falta INSERT para mt_app.");
            Assert.True(await HasPrivilegeAsync(admin, table, "UPDATE", ct), $"{table}: falta UPDATE para mt_app.");
            Assert.False(await HasPrivilegeAsync(admin, table, "DELETE", ct), $"{table}: mt_app conserva DELETE.");
        }

        // Las tablas de auditoría e historial son append-only también a nivel de privilegios de PostgreSQL.
        foreach (var table in appendOnly)
        {
            Assert.True(await HasPrivilegeAsync(admin, table, "SELECT", ct), $"{table}: falta SELECT para mt_app.");
            Assert.True(await HasPrivilegeAsync(admin, table, "INSERT", ct), $"{table}: falta INSERT para mt_app.");
            Assert.False(await HasPrivilegeAsync(admin, table, "UPDATE", ct), $"{table}: mt_app conserva UPDATE.");
            Assert.False(await HasPrivilegeAsync(admin, table, "DELETE", ct), $"{table}: mt_app conserva DELETE.");
        }

        await using var defaultAcl = new NpgsqlCommand("SELECT count(*) FROM pg_default_acl", admin);
        Assert.Equal(0L, (long)(await defaultAcl.ExecuteScalarAsync(ct))!);
    }

    /// <summary>Los catálogos globales de referencia: cada entidad de <c>Domain.ReferenceData</c> que mapea el modelo.</summary>
    private static string[] ReferenceCatalogTables(IModel model) =>
    [
        .. model.GetEntityTypes()
            .Where(entity => entity.ClrType.Namespace == typeof(Country).Namespace && entity.GetTableName() is not null)
            .Select(entity => $"{entity.GetSchema()}.\"{entity.GetTableName()}\"")
            .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal),
    ];

    /// <summary>
    /// Las tablas append-only: las del trigger <c>prevent_update_delete</c> (<c>PreventUpdateDelete</c>) y
    /// <see cref="SecurityEvents"/>.
    /// </summary>
    private static async Task<string[]> AppendOnlyTablesAsync(NpgsqlConnection connection, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand("""
            SELECT format('%I.%I', ns.nspname, cls.relname)
            FROM pg_trigger trg
            JOIN pg_class cls ON cls.oid = trg.tgrelid
            JOIN pg_namespace ns ON ns.oid = cls.relnamespace
            WHERE trg.tgname = 'prevent_update_delete' AND NOT trg.tgisinternal
            """, connection);
        var tables = new List<string> { SecurityEvents };
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct)) tables.Add(reader.GetString(0));
        return [.. tables.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
    }

    internal static async Task<bool> HasPrivilegeAsync(
        NpgsqlConnection connection, string table, string privilege, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand(
            "SELECT has_table_privilege('mt_app', @table, @privilege)", connection);
        command.Parameters.AddWithValue("table", table);
        command.Parameters.AddWithValue("privilege", privilege);
        return (bool)(await command.ExecuteScalarAsync(ct))!;
    }
}

/// <summary>
/// KAN-23: comprueba que la migración de endurecimiento de privilegios sobre tablas globales de referencia y
/// <c>tenant."AuditEntries"</c> revoque en <c>Up</c> y restaure limpiamente en <c>Down</c>.
/// </summary>
public sealed class RuntimeRoleTableGrantsMigrationTests
{
    private const string BeforeRestriction = "20261130160153_AssistantPersonalBudgetAndDeletedExportLabels";
    private const string RestrictionMigration = "20261201004121_RestrictRuntimeReferenceAndAuditPrivileges";

    /// <summary>
    /// Las once que nombra la migración. Su ida y vuelta mira esas y no los catálogos del modelo de hoy: un catálogo que sume
    /// una migración posterior no existe en <see cref="BeforeRestriction"/>.
    /// </summary>
    private static readonly string[] RestrictedCatalogs =
    [
        "platform.\"Countries\"",
        "platform.\"CountryTranslations\"",
        "platform.\"Currencies\"",
        "platform.\"CurrencyTranslations\"",
        "platform.\"Cultures\"",
        "platform.\"CultureTranslations\"",
        "platform.\"TimeZones\"",
        "platform.\"TimeZoneTranslations\"",
        "platform.\"TimeZoneCountries\"",
        "platform.\"TaxIdTypes\"",
        "platform.\"TaxIdTypeTranslations\"",
    ];

    [Fact]
    public async Task Restriction_migration_revokes_in_up_and_restores_in_down()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var isolated = new ApiFactory { ManualDispatch = true };
        await isolated.InitializeAsync();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(isolated.AdminConnectionString);
        options.UseOpenIddict<Guid>();
        await using var context = new ApplicationDbContext(options.Options, new TenantContext());
        var migrator = context.GetService<IMigrator>();

        await using var admin = new NpgsqlConnection(isolated.AdminConnectionString);
        await admin.OpenAsync(ct);

        await migrator.MigrateAsync(RestrictionMigration, ct);
        foreach (var table in RestrictedCatalogs)
        {
            Assert.False(await RuntimeRoleTableGrantsTests.HasPrivilegeAsync(admin, table, "DELETE", ct));
        }

        Assert.False(await RuntimeRoleTableGrantsTests.HasPrivilegeAsync(admin, "tenant.\"AuditEntries\"", "UPDATE", ct));
        Assert.False(await RuntimeRoleTableGrantsTests.HasPrivilegeAsync(admin, "tenant.\"AuditEntries\"", "DELETE", ct));

        await migrator.MigrateAsync(BeforeRestriction, ct);
        foreach (var table in RestrictedCatalogs)
        {
            Assert.True(await RuntimeRoleTableGrantsTests.HasPrivilegeAsync(admin, table, "DELETE", ct));
        }

        Assert.True(await RuntimeRoleTableGrantsTests.HasPrivilegeAsync(admin, "tenant.\"AuditEntries\"", "UPDATE", ct));
        Assert.True(await RuntimeRoleTableGrantsTests.HasPrivilegeAsync(admin, "tenant.\"AuditEntries\"", "DELETE", ct));

        await migrator.MigrateAsync(cancellationToken: ct);
        foreach (var table in RestrictedCatalogs)
        {
            Assert.False(await RuntimeRoleTableGrantsTests.HasPrivilegeAsync(admin, table, "DELETE", ct));
        }

        Assert.False(await RuntimeRoleTableGrantsTests.HasPrivilegeAsync(admin, "tenant.\"AuditEntries\"", "UPDATE", ct));
        Assert.False(await RuntimeRoleTableGrantsTests.HasPrivilegeAsync(admin, "tenant.\"AuditEntries\"", "DELETE", ct));
        Assert.False(context.Database.HasPendingModelChanges());
    }
}

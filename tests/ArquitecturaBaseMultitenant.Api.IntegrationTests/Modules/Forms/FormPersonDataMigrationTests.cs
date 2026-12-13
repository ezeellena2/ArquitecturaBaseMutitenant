using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using FormsUniqueKeys = ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence.UniqueKeys;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

/// <summary>
/// Las tablas de los datos de las personas (E16, B2): <c>FormPersonDataDefinitions</c> y <c>FormPersonDataValues</c> son privadas de
/// cada organización con RLS, el <c>GRANT</c> a <c>mt_app</c> y el trigger que no deja cambiar de organización; la base respalda la
/// clave, el nombre, el miembro y el catálogo de la misma organización. La migración va y vuelve: el Down se niega con un dato o con
/// un valor guardado, antes de cualquier DDL y con la RLS forzada, y sin ellos vuelve atrás y sube otra vez con sus índices.
/// </summary>
public sealed class FormPersonDataMigrationTests
{
    private const string Migration = "20261206153432_FormPersonData";
    private static readonly string[] Tables = ["FormPersonDataDefinitions", "FormPersonDataValues"];
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Rls_isolates_person_data_and_values_across_organizations_and_the_database_backs_the_keys()
    {
        await using var factory = new ApiFactory();
        await factory.InitializeAsync();
        var (tenantA, tenantB) = await TwoOrganizationsAsync(factory);
        await AddDataAsync(factory, tenantA, "zona", "Centro");
        await AddDataAsync(factory, tenantB, "zona", "Norte");

        // mt_app ve solo las filas de su organización, y ninguna sin organización.
        foreach (var table in Tables)
        {
            Assert.Equal(1L, await RuntimeScalarAsync(factory, tenantA, $"""SELECT count(*) FROM tenant."{table}" """));
            Assert.Equal(1L, await RuntimeScalarAsync(factory, tenantB, $"""SELECT count(*) FROM tenant."{table}" """));
            Assert.Equal(0L, await RuntimeScalarAsync(factory, null, $"""SELECT count(*) FROM tenant."{table}" """));
        }

        // Ni escribir en otra organización ni pasar una fila a otra.
        var foreign = await Assert.ThrowsAsync<PostgresException>(() => RuntimeScalarAsync(factory, tenantA, InsertData("otra", "Otra", "@other"),
            ("other", tenantB)));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, foreign.SqlState);
        foreach (var table in Tables)
        {
            await Assert.ThrowsAsync<PostgresException>(() => RuntimeScalarAsync(factory, tenantA,
                $"""WITH c AS (UPDATE tenant."{table}" SET "TenantId" = @other RETURNING 1) SELECT count(*) FROM c""", ("other", tenantB)));
        }

        // La clave y el nombre se repiten solo en otra organización; una fila de valores por miembro; el CHECK ata el catálogo al tipo.
        var key = await Assert.ThrowsAsync<PostgresException>(() => RuntimeScalarAsync(factory, tenantA, InsertData("zona", "Barrio")));
        Assert.Equal((PostgresErrorCodes.UniqueViolation, FormsUniqueKeys.FormPersonDataKey), (key.SqlState, key.ConstraintName));
        var name = await Assert.ThrowsAsync<PostgresException>(() => RuntimeScalarAsync(factory, tenantA, InsertData("barrio", " zona")));
        Assert.Equal((PostgresErrorCodes.UniqueViolation, FormsUniqueKeys.FormPersonDataName), (name.SqlState, name.ConstraintName));
        var member = await Assert.ThrowsAsync<PostgresException>(() => RuntimeScalarAsync(factory, tenantA, InsertValues("'{}'::jsonb")));
        Assert.Equal((PostgresErrorCodes.UniqueViolation, FormsUniqueKeys.FormPersonDataMember), (member.SqlState, member.ConstraintName));
        var check = await Assert.ThrowsAsync<PostgresException>(() => RuntimeScalarAsync(factory, tenantA, """
            WITH c AS (INSERT INTO tenant."FormPersonDataDefinitions" ("Id", "TenantId", "CreatedAtUtc", "Name", "NameNormalized", "Key", "Type", "Position", "IsActive") VALUES (gen_random_uuid(), @tenant, now(), 'Rubro', 'RUBRO', 'rubro', 'Catalog', 1, true) RETURNING 1) SELECT count(*) FROM c
            """));
        Assert.Equal(PostgresErrorCodes.CheckViolation, check.SqlState);

        // El catálogo de otra organización no existe para la FK compuesta.
        var catalogB = await ManualCatalogAsync(factory, tenantB);
        var catalog = await Assert.ThrowsAsync<PostgresException>(() => RuntimeScalarAsync(factory, tenantA, """
            WITH c AS (INSERT INTO tenant."FormPersonDataDefinitions" ("Id", "TenantId", "CreatedAtUtc", "Name", "NameNormalized", "Key", "Type", "CatalogId", "Position", "IsActive") VALUES (gen_random_uuid(), @tenant, now(), 'Rubro', 'RUBRO', 'rubro', 'Catalog', @catalog, 1, true) RETURNING 1) SELECT count(*) FROM c
            """, ("catalog", catalogB)));
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, catalog.SqlState);
    }

    [Fact]
    public async Task Down_refuses_to_lose_a_data_item_or_a_value_and_goes_back_and_up_without_them()
    {
        await using var factory = ApiFactory.ForMigrationBeforeBankEntities();
        await factory.InitializeAsync();
        var (tenantId, _) = await TwoOrganizationsAsync(factory);
        var dataId = await AddDataAsync(factory, tenantId, "zona", "Centro");
        await using var db = AdminContext(factory);
        var migrator = db.GetService<IMigrator>();
        var migrations = db.Database.GetMigrations().ToArray();
        var before = migrations[Array.IndexOf(migrations, Migration) - 1];

        // Después de cada negativa queda una sola de las dos cosas: el valor y, después, ninguna.
        string[] onlyOneLeft =
        [
            """WITH d AS (DELETE FROM tenant."FormPersonDataDefinitions" WHERE "Id" = @data RETURNING 1) SELECT count(*) FROM d""",
            """WITH v AS (UPDATE tenant."FormPersonDataValues" SET "Values" = DEFAULT RETURNING 1) SELECT count(*) FROM v""",
        ];
        foreach (var next in onlyOneLeft)
        {
            var refused = await Assert.ThrowsAsync<PostgresException>(() => migrator.MigrateAsync(before, Ct));
            Assert.Equal(PostgresErrorCodes.RaiseException, refused.SqlState);
            Assert.Contains(Migration, await db.Database.GetAppliedMigrationsAsync(Ct));
            foreach (var table in Tables)
                Assert.True(await AdminScalarAsync<bool>(factory, RlsForced(table)), table);
            Assert.Equal(1L, await RuntimeScalarAsync(factory, tenantId, next, ("data", dataId)));
        }

        // Sin datos ni valores, vuelve atrás aunque quede la fila vacía de una persona, y sube otra vez con su RLS, su GRANT y sus índices.
        await migrator.MigrateAsync(before, Ct);
        Assert.DoesNotContain(Migration, await db.Database.GetAppliedMigrationsAsync(Ct));
        Assert.Equal(0L, await AdminScalarAsync<long>(factory, """SELECT count(*) FROM pg_tables WHERE schemaname = 'tenant' AND tablename LIKE 'FormPersonData%'"""));

        await migrator.MigrateAsync(Migration, Ct);
        foreach (var table in Tables)
        {
            Assert.True(await AdminScalarAsync<bool>(factory, RlsForced(table)), table);
            Assert.True(await AdminScalarAsync<bool>(factory,
                $"""SELECT has_table_privilege('mt_app', 'tenant."{table}"', 'SELECT, INSERT, UPDATE, DELETE')"""), table);
        }

        Assert.Equal(4L, await AdminScalarAsync<long>(factory, $"""
            SELECT count(*) FROM pg_indexes WHERE schemaname = 'tenant' AND (indexname IN ('{FormsUniqueKeys.FormPersonDataName}', '{FormsUniqueKeys.FormPersonDataKey}', '{FormsUniqueKeys.FormPersonDataMember}') AND indexdef LIKE 'CREATE UNIQUE INDEX%' OR indexname = 'IX_FormPersonDataValues_Values' AND indexdef LIKE '%USING gin ("Values" jsonb_path_ops)%')
            """));
        Assert.Equal(1L, await RuntimeScalarAsync(factory, tenantId, InsertData("zona", "Centro")));

        await migrator.MigrateAsync(cancellationToken: Ct);
        Assert.False(db.Database.HasPendingModelChanges());
    }

    private static string RlsForced(string table) => $"""SELECT relforcerowsecurity FROM pg_class WHERE oid = 'tenant."{table}"'::regclass""";

    private static string InsertData(string key, string name, string tenant = "@tenant") => $"""
        WITH c AS (INSERT INTO tenant."FormPersonDataDefinitions" ("Id", "TenantId", "CreatedAtUtc", "Name", "NameNormalized", "Key", "Type", "Position", "IsActive") VALUES (gen_random_uuid(), {tenant}, now(), '{name}', upper(trim('{name}')), '{key}', 'Text', 0, true) RETURNING 1) SELECT count(*) FROM c
        """;

    private static string InsertValues(string values) => $"""
        WITH c AS (INSERT INTO tenant."FormPersonDataValues" ("Id", "TenantId", "CreatedAtUtc", "MemberId", "Values") SELECT gen_random_uuid(), @tenant, now(), m."Id", {values} FROM tenant."Members" m LIMIT 1 RETURNING 1) SELECT count(*) FROM c
        """;

    /// <summary>Un dato de texto y el valor de la persona de la organización, escritos como la Api: con <c>mt_app</c> y su alcance.</summary>
    private static async Task<Guid> AddDataAsync(ApiFactory factory, Guid tenantId, string key, string value)
    {
        var id = Guid.CreateVersion7();
        Assert.Equal(1L, await RuntimeScalarAsync(factory, tenantId, """
            WITH c AS (INSERT INTO tenant."FormPersonDataDefinitions" ("Id", "TenantId", "CreatedAtUtc", "Name", "NameNormalized", "Key", "Type", "Position", "IsActive") VALUES (@data, @tenant, now(), 'Zona', 'ZONA', @key, 'Text', 0, true) RETURNING 1) SELECT count(*) FROM c
            """, ("data", id), ("key", key)));
        Assert.Equal(1L, await RuntimeScalarAsync(factory, tenantId, InsertValues("jsonb_build_object(@data::text, @value)"),
            ("data", id), ("value", value)));
        return id;
    }

    private static async Task<Guid> ManualCatalogAsync(ApiFactory factory, Guid tenantId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var catalog = FormCatalog.CreateManual("Zonas", null, FormCatalogValueType.Text);
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            services.GetRequiredService<IFormCatalogRepository>().Add(catalog);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess, saved.IsFailure ? saved.Error.Code : null);
        return catalog.Id;
    }

    private static async Task<(Guid First, Guid Second)> TwoOrganizationsAsync(ApiFactory factory)
    {
        using var client = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var owner = await AccountJourney.RegisterAsync(factory, client, Ct);
        var suffix = Guid.NewGuid().ToString("N")[..8];
        return (await OrganizationJourney.StageAsync(factory, owner, "Datos de las personas A " + suffix, Ct),
            await OrganizationJourney.StageAsync(factory, owner, "Datos de las personas B " + suffix, Ct));
    }

    private static async Task<long> RuntimeScalarAsync(ApiFactory factory, Guid? tenantId, string sql,
        params (string Name, object Value)[] parameters)
    {
        await using var connection = await RuntimeRoleConnection.OpenAsync(factory.RuntimeConnectionString, tenantId, Ct);
        await using var command = new NpgsqlCommand(sql, connection);
        if (tenantId is { } tenant) command.Parameters.AddWithValue("tenant", tenant);
        foreach (var (name, value) in parameters) command.Parameters.AddWithValue(name, value);
        return Convert.ToInt64(await command.ExecuteScalarAsync(Ct), System.Globalization.CultureInfo.InvariantCulture);
    }

    private static async Task<T> AdminScalarAsync<T>(ApiFactory factory, string sql)
    {
        await using var connection = new NpgsqlConnection(factory.AdminConnectionString);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand(sql, connection);
        return (T)(await command.ExecuteScalarAsync(Ct))!;
    }

    private static ApplicationDbContext AdminContext(ApiFactory factory)
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(factory.AdminConnectionString);
        options.UseOpenIddict<Guid>();
        return new ApplicationDbContext(options.Options, new NoTenant());
    }

    private sealed class NoTenant : ITenantContext
    {
        public Guid? TenantId => null;
        public TenantKind? TenantKind => null;
        public Guid RequiredTenantId => throw new InvalidOperationException("No tenant.");
    }
}

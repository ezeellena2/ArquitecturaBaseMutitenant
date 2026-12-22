using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

public sealed partial class FormCatalogsMigrationTests
{
    [Fact]
    public async Task Backfill_recovers_each_writer_only_for_its_organization_without_certifying_missing_history()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var isolated = ApiFactory.ForSchemaMigration();
        await isolated.InitializeAsync();
        var (first, tenant, _) = await FormsTestData.BusinessAsync(isolated, "Uso recuperable");
        using var owner = first;
        var (second, other, _) = await FormsTestData.BusinessAsync(isolated, "Historia perdida");
        using var peer = second;
        using var manager = await FormsTestData.MemberAsync(isolated, tenant, Permissions.Forms.CatalogsManage);
        using var otherManager = await FormsTestData.MemberAsync(isolated, other, Permissions.Forms.CatalogsManage);
        using var viewer = await FormsTestData.MemberAsync(isolated, tenant, Permissions.Forms.CatalogsRead);

        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(isolated.AdminConnectionString);
        options.UseOpenIddict<Guid>();
        await using var db = new ApplicationDbContext(options.Options, new NoTenant());
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync(BeforeHistory, ct);
        var catalogs = LegacyOrigins.ToDictionary(origin => origin, _ => (Id: Guid.CreateVersion7(), Option: Guid.CreateVersion7()));
        Assert.Equal(9, catalogs.Count);
        await SeedLegacyWritersAsync(isolated, tenant, catalogs, true, ct);
        await SeedLegacyWritersAsync(isolated, other, catalogs, false, ct);

        var capture = Assert.Single(db.Database.GetMigrations(), name => name.EndsWith("_FormCatalogUseHistory", StringComparison.Ordinal));
        await migrator.MigrateAsync(capture, ct);
        await AssertVisibleHistoryAsync(isolated, tenant, [], ct);
        await migrator.MigrateAsync(cancellationToken: ct);
        await AssertVisibleHistoryAsync(isolated, tenant, catalogs.Values.Select(c => c.Id).ToArray(), ct);
        await AssertVisibleHistoryAsync(isolated, other, [], ct);
        const string births = """SELECT count(*) FROM tenant."FormCatalogHistoryKeys" WHERE NOT "IsOption" """;
        Assert.Equal(0L, await InTenantAsync(isolated, tenant, births, tenant, ct));
        Assert.Equal(0L, await InTenantAsync(isolated, other, births, other, ct));
        foreach (var (origin, catalog) in catalogs)
        {
            var path = $"{FormsTestData.Catalogs}/{catalog.Id}/deletion";
            await AssertHistoryPreviewAsync(manager, path, origin, "Used", ct);
            await AssertHistoryPreviewAsync(otherManager, path, origin, "HistoryIncomplete", ct);
        }
        using var denied = await viewer.GetAsync($"{FormsTestData.Catalogs}/{catalogs["draft"].Id}/deletion", ct);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
    }

    private static async Task SeedLegacyWritersAsync(ApiFactory factory, Guid tenant, Dictionary<string, (Guid Id, Guid Option)> catalogs,
        bool withReferences, CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(factory.RuntimeConnectionString);
        await connection.OpenAsync(ct);
        await using var enter = new NpgsqlCommand("SELECT set_config('app.tenant_id', @org, false)", connection);
        enter.Parameters.AddWithValue("org", tenant.ToString());
        await enter.ExecuteNonQueryAsync(ct);
        await using var form = new NpgsqlCommand("""
            INSERT INTO tenant."FormDefinitions" ("TenantId", "Id", "CreatedAtUtc", "Name", "Prefix", "Audience", "Draft")
            VALUES (@tenant, gen_random_uuid(), now(), 'Origen privado', 'ORI', 'Both', '{"questions":[]}');
            """, connection);
        form.Parameters.AddWithValue("tenant", tenant);
        await form.ExecuteNonQueryAsync(ct);
        if (withReferences)
        {
            await using var answer = new NpgsqlCommand(LegacyAnswer, connection);
            answer.Parameters.AddWithValue("tenant", tenant);
            await answer.ExecuteNonQueryAsync(ct);
        }
        foreach (var (origin, catalog) in catalogs)
        {
            // La opción tiene la misma clave en las dos organizaciones. Solo una guarda referencias a ella.
            await using var command = new NpgsqlCommand("""
                INSERT INTO tenant."FormCatalogs" ("TenantId", "Id", "Name", "Source", "ValueType", "IsActive", "CreatedAtUtc")
                VALUES (@tenant, @id, @origin, 'Manual', 'Text', true, now());
                INSERT INTO tenant."FormCatalogItems" ("TenantId", "Id", "CatalogId", "Position", "Code", "CodeNormalized", "Text", "IsActive", "ValueType", "CreatedAtUtc")
                VALUES (@tenant, @option, @id, 0, 'S', 'S', 'Chico', true, 'Text', now());
                """ + (withReferences ? LegacyWrite(origin) : ""), connection);
            command.Parameters.AddWithValue("tenant", tenant);
            command.Parameters.AddWithValue("origin", origin);
            command.Parameters.AddWithValue("id", catalog.Id);
            command.Parameters.AddWithValue("option", catalog.Option);
            Assert.Equal(withReferences ? 3 : 2, await command.ExecuteNonQueryAsync(ct));
        }
        if (!withReferences)
        {
            await using var erased = new NpgsqlCommand(LegacyDraft + """
                ; UPDATE tenant."FormDefinitions" SET "Draft" = '{"questions":[]}' WHERE "TenantId" = @tenant AND "Prefix" = 'ORI';
                """, connection);
            erased.Parameters.AddWithValue("tenant", tenant);
            erased.Parameters.AddWithValue("id", catalogs["draft"].Id);
            Assert.Equal(2, await erased.ExecuteNonQueryAsync(ct));
        }
    }

    private static async Task AssertVisibleHistoryAsync(ApiFactory factory, Guid tenant, Guid[] expected, CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(factory.RuntimeConnectionString);
        await connection.OpenAsync(ct);
        await using var enter = new NpgsqlCommand("SELECT set_config('app.tenant_id', @org, false)", connection);
        enter.Parameters.AddWithValue("org", tenant.ToString());
        await enter.ExecuteNonQueryAsync(ct);
        // Sin filtro explícito: una fuga de RLS también hace fallar la comparación.
        await using var marks = new NpgsqlCommand("""SELECT "CatalogId" FROM tenant."FormCatalogUses" """, connection);
        await using var rows = await marks.ExecuteReaderAsync(ct);
        var actual = new List<Guid>();
        while (await rows.ReadAsync(ct)) actual.Add(rows.GetGuid(0));
        Assert.Equal(expected.Order(), actual.Order());
    }

    private static async Task AssertHistoryPreviewAsync(HttpClient client, string path, string origin, string expected, CancellationToken ct)
    {
        var body = await client.GetFromJsonAsync<JsonElement>(path, ct);
        Assert.Equal(["canDelete", "ownOptionCount", "reason", "version"], body.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        Assert.False(body.GetProperty("canDelete").GetBoolean());
        Assert.True(body.GetProperty("reason").GetString() == expected, origin + " · " + expected);
    }
}

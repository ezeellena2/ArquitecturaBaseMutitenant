using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using static ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms.FormFolderTestData;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

/// <summary>La versión anterior conserva los recursos y no se admite perder el emoji de ninguna de las dos tablas.</summary>
public sealed class FormResourceIconsMigrationTests
{
    [Fact]
    public async Task A_downgrade_requires_both_tables_to_be_clear_and_keeps_isolation_on_refusal()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = ApiFactory.ForSchemaMigration();
        await factory.InitializeAsync();
        var (client, organization, _) = await FormsTestData.BusinessAsync(factory, "Símbolos del taller");
        using var owner = client;
        var form = FormPath(IdOf(await CreateDraftFormAsync(owner, "Cierre diario")));
        var catalog = CatalogPath((await FormsTestData.CreateManualAsync(factory, organization, "Artículos")).Id);
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(factory.AdminConnectionString);
        options.UseOpenIddict<Guid>();
        await using var db = new ApplicationDbContext(options.Options, new TenantContext());
        var migrator = db.GetService<IMigrator>();
        var all = db.Database.GetMigrations().ToArray();
        var index = Array.FindIndex(all, id => id.EndsWith("_FormResourceIcons", StringComparison.Ordinal));
        Assert.True(index > 0);
        var before = all[index - 1];
        await migrator.MigrateAsync(before, ct);
        Assert.DoesNotContain(all[index], await db.Database.GetAppliedMigrationsAsync(ct));
        await migrator.MigrateAsync(cancellationToken: ct);
        await using var admin = NpgsqlDataSource.Create(factory.AdminConnectionString);
        await CheckAsync(form, "Cierre diario");
        await CheckAsync(catalog, "Artículos");

        async Task CheckAsync(string path, string name)
        {
            var previous = await owner.GetFromJsonAsync<JsonElement>(path, ct);
            Assert.Equal(name, previous.GetProperty("name").GetString());
            Assert.False(previous.TryGetProperty("icon", out _));
            const string icon = "🧑🏾‍💻";
            using var change = await owner.PutAsJsonAsync(path + "/icon",
                new { icon, expectedIcon = (string?)null, version = VersionOf(previous) }, ct);
            await ReadAsync(change);
            var refused = await Assert.ThrowsAsync<PostgresException>(() => migrator.MigrateAsync(before, ct));
            Assert.Equal(PostgresErrorCodes.RaiseException, refused.SqlState);
            Assert.Equal("Saved form or catalog icons prevent rollback", refused.MessageText);
            Assert.Contains(all[index], await db.Database.GetAppliedMigrationsAsync(ct));
            await migrator.MigrateAsync(cancellationToken: ct);
            await using var query = admin.CreateCommand("""
                SELECT count(*) FROM pg_class c JOIN pg_namespace n ON c.relnamespace = n.oid
                WHERE n.nspname = 'tenant' AND c.relname IN ('FormDefinitions', 'FormCatalogs')
                AND c.relrowsecurity AND c.relforcerowsecurity
                """);
            Assert.Equal(2L, Assert.IsType<long>(await query.ExecuteScalarAsync(ct)));
            var preserved = await owner.GetFromJsonAsync<JsonElement>(path, ct);
            Assert.Equal(icon, preserved.GetProperty("icon").GetString());
            using var clear = await owner.PutAsJsonAsync(path + "/icon",
                new { icon = (string?)null, expectedIcon = icon, version = VersionOf(preserved) }, ct);
            Assert.Equal(JsonValueKind.Null, (await ReadAsync(clear)).GetProperty("icon").ValueKind);
        }
    }
}

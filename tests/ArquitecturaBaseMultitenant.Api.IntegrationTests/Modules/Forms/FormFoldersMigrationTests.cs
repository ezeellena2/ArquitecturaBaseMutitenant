using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

/// <summary>
/// Volver a la versión anterior no se lleva las carpetas de nadie: sin ninguna, la migración de la E26 sale y vuelve a entrar; con una sola,
/// en cualquier organización, se niega y la conserva.
/// </summary>
public sealed class FormFoldersMigrationTests
{
    [Fact]
    public async Task It_comes_and_goes_while_there_are_no_folders_and_refuses_to_leave_with_one()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = ApiFactory.ForSchemaMigration();
        await factory.InitializeAsync();
        var (client, _, _) = await FormsTestData.BusinessAsync(factory, "Migración de carpetas");
        using var owner = client;

        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(factory.AdminConnectionString);
        options.UseOpenIddict<Guid>();
        await using var db = new ApplicationDbContext(options.Options, new TenantContext());
        var migrator = db.GetService<IMigrator>();
        var migrations = db.Database.GetMigrations().ToArray();
        var index = Array.FindIndex(migrations, name => name.EndsWith("_FormFolders", StringComparison.Ordinal));
        Assert.True(index > 0);
        await using var admin = NpgsqlDataSource.Create(factory.AdminConnectionString);

        await migrator.MigrateAsync(migrations[index - 1], ct);
        Assert.Equal(0L, await ProtectedTablesAsync());
        await migrator.MigrateAsync(cancellationToken: ct);
        Assert.Equal(3L, await ProtectedTablesAsync());

        var folder = await FormFolderTestData.CreateFolderAsync(owner, "Ventas");
        var refused = await Assert.ThrowsAsync<PostgresException>(() => migrator.MigrateAsync(migrations[index - 1], ct));
        Assert.Equal(PostgresErrorCodes.RaiseException, refused.SqlState);
        Assert.Equal("FormFolders cannot be reverted with saved folders or links", refused.MessageText);
        Assert.Contains(migrations[index], await db.Database.GetAppliedMigrationsAsync(ct));

        // Las que hayan llegado después sí se revirtieron: se vuelve a la última, como en un despliegue que se arrepiente.
        await migrator.MigrateAsync(cancellationToken: ct);
        Assert.Equal("Ventas", (await FormFolderTestData.DetailAsync(owner, FormFolderTestData.IdOf(folder))).GetProperty("name").GetString());
        // Mirar sin la RLS forzada para negarse no puede dejarla apagada.
        Assert.Equal(3L, await ProtectedTablesAsync());

        async Task<long> ProtectedTablesAsync()
        {
            await using var query = admin.CreateCommand("""
                SELECT count(*) FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
                WHERE n.nspname = 'tenant' AND c.relname IN ('FormFolders', 'FormFolderForms', 'FormFolderCatalogs')
                AND c.relrowsecurity AND c.relforcerowsecurity
                """);
            return Assert.IsType<long>(await query.ExecuteScalarAsync(ct));
        }
    }
}

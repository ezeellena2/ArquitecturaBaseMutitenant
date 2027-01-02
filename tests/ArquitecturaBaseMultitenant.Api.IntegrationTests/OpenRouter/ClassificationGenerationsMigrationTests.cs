using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.OpenRouter;

/// <summary>Una copia anterior sigue escribiendo sin la referencia. Volver atrás se niega mientras quede un cargo por acreditar.</summary>
public sealed class ClassificationGenerationsMigrationTests
{
    [Fact]
    public async Task Rollback_waits_until_every_generation_has_its_charge()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var isolated = ApiFactory.ForSchemaMigration();
        await isolated.InitializeAsync();
        await using var db = new DesignTimeApplicationDbContextFactory().CreateDbContext([]);
        db.Database.SetConnectionString(isolated.AdminConnectionString);
        var migrator = db.GetService<IMigrator>();
        var migrations = db.Database.GetMigrations().ToArray();
        var index = Array.FindIndex(migrations, name => name.EndsWith("_ClassificationGenerations", StringComparison.Ordinal));
        Assert.True(index > 0);
        var previous = migrations[index - 1];
        await migrator.MigrateAsync(previous, ct);
        await WriteAsPreviousVersionAsync(db, ct);
        await migrator.MigrateAsync(migrations[index], ct);
        await WriteAsPreviousVersionAsync(db, ct);

        await db.Database.ExecuteSqlAsync($"""UPDATE platform."PlatformClassificationOffers" SET "GenerationId" = 'gen-ficticia'""", ct);
        var error = await Assert.ThrowsAsync<PostgresException>(() => migrator.MigrateAsync(previous, ct));
        Assert.Equal("Cannot remove generations with pending charges", error.MessageText);

        await db.Database.ExecuteSqlAsync($"""UPDATE platform."PlatformClassificationOffers" SET "Reference" = "OperationId"::text, "Confirmed" = 0""", ct);
        await migrator.MigrateAsync(previous, ct);
        Assert.DoesNotContain(migrations[index], await db.Database.GetAppliedMigrationsAsync(ct));
    }

    private static Task<int> WriteAsPreviousVersionAsync(ApplicationDbContext db, CancellationToken ct) => db.Database.ExecuteSqlAsync($"""
        INSERT INTO platform."PlatformClassificationOffers" ("OperationId","OrganizationId","Revision","AttemptId","OperatorId",
            "SourceChannel","CredentialVersion","SettingsVersion","Currency","Daily","Monthly","TariffId","Model","Provider","MaxTokens",
            "Ceiling","FromUtc","UntilUtc","TurnId","WindowId","DayUtc","ExpiresAtUtc","Authorized","CanReconcile")
        VALUES (gen_random_uuid(),gen_random_uuid(),2,gen_random_uuid(),gen_random_uuid(),'helpdesk',1,1,'USD',1,5,gen_random_uuid(),
            'example/classifier','example',300,0.01,now(),now(),gen_random_uuid(),gen_random_uuid(),current_date,now(),true,true)
        """, ct);
}

using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Tenancy;

/// <summary>AV-00I. El reparto recorre también los espacios personales y repara las escrituras de la copia anterior sin rotar períodos.</summary>
public sealed class MembershipPeriodMigrationTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Backfill_repairs_legacy_writes_with_forced_rls_and_can_be_repeated_and_rolled_back()
    {
        await using var factory = ApiFactory.ForSchemaMigration(backgroundJobs: false);
        await factory.InitializeAsync();
        using var client = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var owner = await AccountJourney.RegisterAsync(factory, client, Ct);
        var personal = (await client.GetFromJsonAsync<JsonElement>("/api/me", Ct)).GetProperty("activeTenantId").GetGuid();
        var first = await OrganizationJourney.StageAsync(factory, owner, "Norte", Ct);
        var second = await OrganizationJourney.StageAsync(factory, owner, "Sur", Ct);
        var paused = await OrganizationJourney.AddNamedMemberAsync(factory, first, "Pausa", Ct);
        var pending = await OrganizationJourney.AddNamedMemberAsync(factory, first, "Invitación", Ct);
        var gone = await OrganizationJourney.AddNamedMemberAsync(factory, first, "Salida", Ct);
        var reissued = await OrganizationJourney.AddNamedMemberAsync(factory, first, "Reingreso", Ct);

        await using var scope = factory.Services.CreateAsyncScope();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(factory.AdminConnectionString);
        options.UseOpenIddict<Guid>();
        await using var db = new ApplicationDbContext(options.Options, scope.ServiceProvider.GetRequiredService<ITenantContext>());
        var migrator = db.GetService<IMigrator>();
        var migrations = db.Database.GetMigrations().ToArray();
        var position = Array.FindIndex(migrations, id => id.EndsWith("_MembershipPeriod", StringComparison.Ordinal));
        Assert.InRange(position, 1, migrations.Length - 3);
        Assert.EndsWith("_MembershipPeriodBackfill", migrations[position + 1], StringComparison.Ordinal);
        Assert.EndsWith("_MembershipPeriodIndex", migrations[position + 2], StringComparison.Ordinal);
        var previous = migrations[position - 1];
        var column = migrations[position];
        var index = migrations[position + 2];
        await migrator.MigrateAsync(previous, Ct);
        await using var connection = new NpgsqlConnection(factory.AdminConnectionString);
        await connection.OpenAsync(Ct);
        await SetStatusAsync(paused, "Inactive");
        await SetStatusAsync(pending, "Invited");
        await SetStatusAsync(gone, "Removed");
        await migrator.MigrateAsync(index, Ct);

        var original = await PeriodsAsync(first);
        Assert.Equal(3, original.Count);
        Assert.Contains(paused, original.Keys);
        Assert.DoesNotContain(gone, original.Keys);
        Assert.DoesNotContain(pending, original.Keys);
        await using var duplicate = new NpgsqlCommand("""
            UPDATE tenant."Members" SET "PeriodId" = @period WHERE "Id" = @id
            """, connection);
        duplicate.Parameters.AddWithValue("period", original[paused]);
        duplicate.Parameters.AddWithValue("id", reissued);
        var rejected = await Assert.ThrowsAsync<PostgresException>(() => duplicate.ExecuteNonQueryAsync(Ct));
        Assert.Equal(PostgresErrorCodes.UniqueViolation, rejected.SqlState);
        Assert.Equal("IX_Members_TenantId_PeriodId", rejected.ConstraintName);
        var other = Assert.Single(await PeriodsAsync(second));
        var own = Assert.Single(await PeriodsAsync(personal));
        Assert.Equal(5, original.Values.Append(other.Value).Append(own.Value).Distinct().Count());

        // La versión vieja solo actualiza el estado. El Down del reparto conserva los identificadores.
        await SetStatusAsync(pending, "Active");
        await SetStatusAsync(paused, "Removed");
        await SetStatusAsync(reissued, "Removed");
        await SetStatusAsync(reissued, "Invited");
        await migrator.MigrateAsync(column, Ct);
        Assert.Equal(original, await PeriodsAsync(first));
        await migrator.MigrateAsync(index, Ct);
        var repaired = await PeriodsAsync(first);
        Assert.Equal(2, repaired.Count);
        Assert.Contains(pending, repaired.Keys);
        var stable = Assert.Single(original, pair => pair.Key != paused && pair.Key != reissued);
        Assert.Equal(stable.Value, repaired[stable.Key]);
        Assert.Equal(other, Assert.Single(await PeriodsAsync(second)));
        Assert.Equal(own, Assert.Single(await PeriodsAsync(personal)));

        await using var validate = new NpgsqlCommand("""
            ALTER TABLE tenant."Members" ADD CONSTRAINT test_membership_period
              CHECK (("Status" IN ('Active','Inactive')) = ("PeriodId" IS NOT NULL)) NOT VALID;
            ALTER TABLE tenant."Members" VALIDATE CONSTRAINT test_membership_period;
            ALTER TABLE tenant."Members" DROP CONSTRAINT test_membership_period;
            SELECT relforcerowsecurity FROM pg_class WHERE oid = 'tenant."Members"'::regclass
            """, connection);
        Assert.True((bool)(await validate.ExecuteScalarAsync(Ct))!);
        await migrator.MigrateAsync(previous, Ct);
        Assert.DoesNotContain(column, await db.Database.GetAppliedMigrationsAsync(Ct));
        await migrator.MigrateAsync(index, Ct);
        Assert.Equal(2, (await PeriodsAsync(first)).Count);
        Assert.False(db.Database.HasPendingModelChanges());

        async Task EnterAsync(Guid tenant)
        {
            await using var command = new NpgsqlCommand("SELECT set_config('app.tenant_id', @tenant, false)", connection);
            command.Parameters.AddWithValue("tenant", tenant.ToString());
            await command.ExecuteNonQueryAsync(Ct);
        }

        async Task SetStatusAsync(Guid member, string status)
        {
            await EnterAsync(first);
            await using var command = new NpgsqlCommand("""UPDATE tenant."Members" SET "Status" = @status WHERE "Id" = @id""", connection);
            command.Parameters.AddWithValue("id", member);
            command.Parameters.AddWithValue("status", status);
            Assert.Equal(1, await command.ExecuteNonQueryAsync(Ct));
        }

        async Task<Dictionary<Guid, Guid>> PeriodsAsync(Guid tenant)
        {
            await EnterAsync(tenant);
            await using var command = new NpgsqlCommand("""SELECT "Id", "PeriodId" FROM tenant."Members" WHERE "PeriodId" IS NOT NULL""", connection);
            await using var reader = await command.ExecuteReaderAsync(Ct);
            var result = new Dictionary<Guid, Guid>();
            while (await reader.ReadAsync(Ct)) result.Add(reader.GetGuid(0), reader.GetGuid(1));
            return result;
        }
    }
}

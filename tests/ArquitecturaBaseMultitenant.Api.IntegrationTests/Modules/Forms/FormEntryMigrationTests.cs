using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

public sealed class FormEntryMigrationTests
{
    [Fact]
    public async Task Down_works_without_app_only_data_and_preserves_the_choice_when_it_refuses()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = ApiFactory.ForMigrationBeforeBankEntities();
        await factory.InitializeAsync();
        var (client, tenantId, _) = await FormsTestData.BusinessAsync(factory, "Migración de carga web");
        using var owner = client;
        using var create = new HttpRequestMessage(HttpMethod.Post, FormsTestData.Forms)
        {
            Content = JsonContent.Create(new { name = "Visita", audience = "Both", questions = Array.Empty<object>() }),
        };
        create.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
        using var response = await owner.SendAsync(create, ct);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        var formId = body.RootElement.GetProperty("id").GetGuid();

        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(factory.AdminConnectionString);
        options.UseOpenIddict<Guid>();
        await using var db = new ApplicationDbContext(options.Options, new NoTenant());
        var migrator = db.GetService<IMigrator>();
        const string before = "20261210141704_ValidateFormLogic";
        const string after = "20261211131810_FormEntry";
        var latest = Assert.Single(await db.Database.GetAppliedMigrationsAsync(ct),
            migration => migration.EndsWith("_FormLocationAccountPrivacy", StringComparison.Ordinal));
        await SetAnswerFilterAsync(factory.AdminConnectionString, tenantId, formId, withFilter: true, ct);
        var answerFilterRefused = await Assert.ThrowsAsync<PostgresException>(() => migrator.MigrateAsync(before, ct));
        Assert.Equal(PostgresErrorCodes.RaiseException, answerFilterRefused.SqlState);
        Assert.Equal("Cannot revert with dependent answer filters in a draft or sealed form", answerFilterRefused.MessageText);
        Assert.Contains(latest, await db.Database.GetAppliedMigrationsAsync(ct));
        await SetAnswerFilterAsync(factory.AdminConnectionString, tenantId, formId, withFilter: false, ct);
        await migrator.MigrateAsync(before, ct);
        Assert.DoesNotContain(after, await db.Database.GetAppliedMigrationsAsync(ct));
        await migrator.MigrateAsync(after, ct);

        await using var connection = new NpgsqlConnection(factory.AdminConnectionString);
        await connection.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await using var enter = new NpgsqlCommand("SELECT set_config('app.tenant_id', @tenant, true)", connection, transaction);
        enter.Parameters.AddWithValue("tenant", tenantId.ToString());
        await enter.ExecuteScalarAsync(ct);
        await using var present = new NpgsqlCommand("""SELECT "AppOnly" FROM tenant."FormDefinitions" WHERE "Id" = @form""",
            connection, transaction);
        present.Parameters.AddWithValue("form", formId);
        Assert.Equal(false, await present.ExecuteScalarAsync(ct));
        await using var update = new NpgsqlCommand("""UPDATE tenant."FormDefinitions" SET "AppOnly" = true WHERE "Id" = @form""",
            connection, transaction);
        update.Parameters.AddWithValue("form", formId);
        Assert.Equal(1, await update.ExecuteNonQueryAsync(ct));
        await transaction.CommitAsync(ct);

        var refused = await Assert.ThrowsAsync<PostgresException>(() => migrator.MigrateAsync(before, ct));
        Assert.Equal(PostgresErrorCodes.RaiseException, refused.SqlState);
        Assert.Equal("FormEntry cannot be reverted with forms configured or published in the app", refused.MessageText);
        Assert.Contains(after, await db.Database.GetAppliedMigrationsAsync(ct));
        await using var forced = new NpgsqlCommand("""
            SELECT count(*) FROM pg_class WHERE relforcerowsecurity
            AND oid IN ('tenant."FormDefinitions"'::regclass, 'tenant."FormVersions"'::regclass)
            """, connection);
        Assert.Equal(2L, await forced.ExecuteScalarAsync(ct));
    }

    private static async Task SetAnswerFilterAsync(string connectionString, Guid tenantId, Guid formId, bool withFilter,
        CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await using var enter = new NpgsqlCommand("SELECT set_config('app.tenant_id', @tenant, true)", connection, transaction);
        enter.Parameters.AddWithValue("tenant", tenantId.ToString());
        await enter.ExecuteScalarAsync(ct);
        await using var update = new NpgsqlCommand("""
            UPDATE tenant."FormDefinitions"
            SET "Draft" = jsonb_set("Draft", '{questions}', CAST(@questions AS jsonb))
            WHERE "Id" = @form AND NOT "AppOnly"
            """, connection, transaction);
        update.Parameters.AddWithValue("form", formId);
        update.Parameters.AddWithValue("questions", withFilter ? """[{"recipientFilters":[{"mode":"answer"}]}]""" : "[]");
        Assert.Equal(1, await update.ExecuteNonQueryAsync(ct));
        await transaction.CommitAsync(ct);
    }

    private sealed class NoTenant : ITenantContext
    {
        public Guid? TenantId => null;
        public TenantKind? TenantKind => null;
        public Guid RequiredTenantId => throw new InvalidOperationException("No tenant.");
    }
}

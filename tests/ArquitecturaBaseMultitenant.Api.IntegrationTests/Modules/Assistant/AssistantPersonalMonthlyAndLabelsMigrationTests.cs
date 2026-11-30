using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Configuration;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant.Persistence.Readers;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Options;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;

/// <summary>
/// ADR 0060 + KAN-33 + KAN-49/KAN-51: la migración suma columnas aditivas y su índice parcial único CONCURRENTLY sin
/// romper filas preexistentes (fallback de MonthlyPersonalBudget null a USD 50) y soporta Up/Down/Up sin pérdida.
/// </summary>
public sealed class AssistantPersonalMonthlyAndLabelsMigrationTests
{
    [Fact]
    public async Task Additive_up_down_up_supports_legacy_platform_settings_and_enforces_personal_month_index()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var isolated = new ApiFactory();
        await isolated.InitializeAsync();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(isolated.AdminConnectionString);
        options.UseOpenIddict<Guid>();
        await using var db = new ApplicationDbContext(options.Options, new NoTenant());
        var migrator = db.GetService<IMigrator>();
        const string previous = "20261129182125_WhatsAppChatIndexes";
        const string current = "20261130160153_AssistantPersonalBudgetAndDeletedExportLabels";

        await migrator.MigrateAsync(previous, ct);
        var platformSettingsId = new Guid("00000000-0000-0000-0000-000000000002");
        var monthId = Guid.CreateVersion7();
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO platform."AssistantPlatformSettings"
                ("Id", "PersonalEnabled", "DefaultModelId", "AllowedModelIds", "Effort", "DailyMessageLimit", "RetentionDays",
                 "MonthlyOrganizationBudgetAmount", "MonthlyOrganizationBudgetCurrency", "HasKeyOverride", "CreatedAtUtc")
            VALUES ({platformSettingsId}, true, {Guid.Empty}, {Array.Empty<Guid>()}, 'Low', 50, 30, 100, 'USD', false, {new DateTime(2026, 10, 1, 0, 0, 0, DateTimeKind.Utc)})
            ON CONFLICT ("Id") DO NOTHING;
            INSERT INTO platform."AssistantBudgetMonths"
                ("Id", "OrganizationId", "Month", "TimeZoneId", "StartUtc", "EndUtc")
            VALUES ({monthId}, {Guid.NewGuid()}, {new DateOnly(2026, 10, 1)}, 'America/Argentina/Buenos_Aires',
                {new DateTime(2026, 10, 1, 3, 0, 0, DateTimeKind.Utc)}, {new DateTime(2026, 11, 1, 3, 0, 0, DateTimeKind.Utc)});
            """, ct);

        await migrator.MigrateAsync(current, ct);

        // Legacy row with NULL MonthlyPersonalBudget columns resolves cleanly to USD 50.
        var reader = new AssistantSettingsReader(db, new NoTenant(), Options.Create(new AssistantOptions()));
        var loaded = await reader.FindPlatformAsync(ct);
        Assert.Equal(50m, loaded.MonthlyPersonalBudget.Amount);
        Assert.Equal("USD", loaded.MonthlyPersonalBudget.Currency.Value);

        await using (var connection = new NpgsqlConnection(isolated.AdminConnectionString))
        {
            await connection.OpenAsync(ct);
            await using var scopeCheck = new NpgsqlCommand(
                """SELECT "Scope" FROM platform."AssistantBudgetMonths" WHERE "Id" = @id""", connection);
            scopeCheck.Parameters.AddWithValue("id", monthId);
            Assert.Equal("Business", await scopeCheck.ExecuteScalarAsync(ct));

            await using var indexCheck = new NpgsqlCommand(
                """SELECT count(*) FROM pg_indexes WHERE schemaname = 'platform' AND tablename = 'AssistantBudgetMonths' AND indexname = 'IX_AssistantBudgetMonths_Personal_Month'""",
                connection);
            Assert.Equal(1L, await indexCheck.ExecuteScalarAsync(ct));
        }

        await migrator.MigrateAsync(previous, ct);
        await migrator.MigrateAsync(current, ct);
        Assert.False(db.Database.HasPendingModelChanges());
    }

    private sealed class NoTenant : ITenantContext
    {
        public Guid? TenantId => null;
        public TenantKind? TenantKind => null;
        public Guid RequiredTenantId => throw new InvalidOperationException("No tenant.");
    }
}

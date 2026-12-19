using System.Globalization;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

/// <summary>
/// Comprueba las defensas de PostgreSQL agregadas en KAN-145: columna <c>ValueType</c> en <c>tenant."FormCatalogItems"</c>,
/// clave foránea compuesta contra <c>tenant."FormCatalogs"</c>, <c>CHECK</c> por tipo sin pisar <c>SingleValue</c> y convivencia
/// con versiones anteriores mediante el trigger de transición (ADR 0060).
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class FormCatalogItemDatabaseConstraintTests(ApiFactory factory)
{
    private const string CurrentMigration = "20261130012201_FormCatalogItemValueType";
    private int _nextPosition;
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Rejects_mismatched_values_per_value_type_and_preserves_SingleValue_constraint()
    {
        using var _ = factory.CreateClient();
        var (tenantId, catalogs) = await SeedCatalogsAsync(factory, Ct);
        await using var sql = await RuntimeRoleConnection.OpenAsync(factory.RuntimeConnectionString, tenantId, Ct);

        // Text: ambos NULL anda incluso inactivo; con número o fecha falla ValueType_Value; con los dos a la vez gana SingleValue.
        await InsertItemAsync(sql, tenantId, catalogs[FormCatalogValueType.Text], "Text", null, null, isActive: false);
        AssertConstraint("CK_FormCatalogItems_ValueType_Value",
            await Assert.ThrowsAsync<PostgresException>(() =>
                InsertItemAsync(sql, tenantId, catalogs[FormCatalogValueType.Text], "Text", 10m, null)));
        AssertConstraint("CK_FormCatalogItems_ValueType_Value",
            await Assert.ThrowsAsync<PostgresException>(() =>
                InsertItemAsync(sql, tenantId, catalogs[FormCatalogValueType.Text], "Text", null, new DateOnly(2026, 6, 1))));
        AssertConstraint("CK_FormCatalogItems_SingleValue",
            await Assert.ThrowsAsync<PostgresException>(() =>
                InsertItemAsync(sql, tenantId, catalogs[FormCatalogValueType.Text], "Text", 1m, new DateOnly(2026, 6, 1))));

        // WholeNumber: enteros (positivos, cero o negativos) e incluso inactivos pasan; null, decimales fraccionarios o fecha fallan.
        await InsertItemAsync(sql, tenantId, catalogs[FormCatalogValueType.WholeNumber], "WholeNumber", 0m, null, isActive: false);
        var wholeId = await InsertItemAsync(sql, tenantId, catalogs[FormCatalogValueType.WholeNumber], "WholeNumber", -7m, null);
        AssertConstraint("CK_FormCatalogItems_ValueType_Value",
            await Assert.ThrowsAsync<PostgresException>(() =>
                InsertItemAsync(sql, tenantId, catalogs[FormCatalogValueType.WholeNumber], "WholeNumber", null, null)));
        AssertConstraint("CK_FormCatalogItems_ValueType_Value",
            await Assert.ThrowsAsync<PostgresException>(() =>
                InsertItemAsync(sql, tenantId, catalogs[FormCatalogValueType.WholeNumber], "WholeNumber", 12.5m, null)));
        AssertConstraint("CK_FormCatalogItems_ValueType_Value",
            await Assert.ThrowsAsync<PostgresException>(() =>
                InsertItemAsync(sql, tenantId, catalogs[FormCatalogValueType.WholeNumber], "WholeNumber", -3.25m, null)));
        AssertConstraint("CK_FormCatalogItems_ValueType_Value",
            await Assert.ThrowsAsync<PostgresException>(() =>
                InsertItemAsync(sql, tenantId, catalogs[FormCatalogValueType.WholeNumber], "WholeNumber", null, new DateOnly(2026, 6, 1))));

        // DecimalNumber: fraccionarios pasan; null o fecha fallan.
        var decimalId = await InsertItemAsync(sql, tenantId, catalogs[FormCatalogValueType.DecimalNumber], "DecimalNumber", 12.5m, null);
        AssertConstraint("CK_FormCatalogItems_ValueType_Value",
            await Assert.ThrowsAsync<PostgresException>(() =>
                InsertItemAsync(sql, tenantId, catalogs[FormCatalogValueType.DecimalNumber], "DecimalNumber", null, null)));
        AssertConstraint("CK_FormCatalogItems_ValueType_Value",
            await Assert.ThrowsAsync<PostgresException>(() =>
                InsertItemAsync(sql, tenantId, catalogs[FormCatalogValueType.DecimalNumber], "DecimalNumber", null, new DateOnly(2026, 6, 1))));

        // NaN: numeric lo admite y es igual a su trunc, pero no es el número de ningún catálogo (decimal no lo representa).
        AssertConstraint("CK_FormCatalogItems_ValueType_Value",
            await Assert.ThrowsAsync<PostgresException>(() => SetNumberToNaNAsync(sql, wholeId)));
        AssertConstraint("CK_FormCatalogItems_ValueType_Value",
            await Assert.ThrowsAsync<PostgresException>(() => SetNumberToNaNAsync(sql, decimalId)));

        // Date: DateValue presente pasa; null o NumberValue fallan.
        await InsertItemAsync(sql, tenantId, catalogs[FormCatalogValueType.Date], "Date", null, new DateOnly(2026, 6, 1));
        AssertConstraint("CK_FormCatalogItems_ValueType_Value",
            await Assert.ThrowsAsync<PostgresException>(() =>
                InsertItemAsync(sql, tenantId, catalogs[FormCatalogValueType.Date], "Date", null, null)));
        AssertConstraint("CK_FormCatalogItems_ValueType_Value",
            await Assert.ThrowsAsync<PostgresException>(() =>
                InsertItemAsync(sql, tenantId, catalogs[FormCatalogValueType.Date], "Date", 1m, null)));
    }

    [Fact]
    public async Task Composite_foreign_key_blocks_mismatched_item_value_type_and_catalog_type_changes()
    {
        using var _ = factory.CreateClient();
        var (tenantId, catalogs) = await SeedCatalogsAsync(factory, Ct);
        await using var sql = await RuntimeRoleConnection.OpenAsync(factory.RuntimeConnectionString, tenantId, Ct);

        await InsertItemAsync(sql, tenantId, catalogs[FormCatalogValueType.WholeNumber], "WholeNumber", 42m, null);

        var mismatchedInsert = await Assert.ThrowsAsync<PostgresException>(() =>
            InsertItemAsync(sql, tenantId, catalogs[FormCatalogValueType.WholeNumber], "Text", null, null));
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, mismatchedInsert.SqlState);
        Assert.Equal("FK_FormCatalogItems_FormCatalogs_TenantId_CatalogId_ValueType", mismatchedInsert.ConstraintName);

        await using var updateCatalog = new NpgsqlCommand(
            """UPDATE tenant."FormCatalogs" SET "ValueType" = 'DecimalNumber' WHERE "TenantId" = @tenant AND "Id" = @catalog""",
            sql);
        updateCatalog.Parameters.AddWithValue("tenant", tenantId);
        updateCatalog.Parameters.AddWithValue("catalog", catalogs[FormCatalogValueType.WholeNumber]);
        var catalogUpdate = await Assert.ThrowsAsync<PostgresException>(() => updateCatalog.ExecuteNonQueryAsync(Ct));
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, catalogUpdate.SqlState);
        Assert.Equal("FK_FormCatalogItems_FormCatalogs_TenantId_CatalogId_ValueType", catalogUpdate.ConstraintName);
    }

    [Fact]
    public async Task Previous_version_insert_without_ValueType_populates_from_catalog_and_still_enforces_check()
    {
        using var _ = factory.CreateClient();
        var (tenantId, catalogs) = await SeedCatalogsAsync(factory, Ct);
        await using var sql = await RuntimeRoleConnection.OpenAsync(factory.RuntimeConnectionString, tenantId, Ct);

        var validId = await InsertWithoutValueTypeAsync(sql, tenantId, catalogs[FormCatalogValueType.WholeNumber], 15m, null);
        await using (var query = new NpgsqlCommand(
            """SELECT "ValueType" FROM tenant."FormCatalogItems" WHERE "TenantId" = @tenant AND "Id" = @id""", sql))
        {
            query.Parameters.AddWithValue("tenant", tenantId);
            query.Parameters.AddWithValue("id", validId);
            Assert.Equal("WholeNumber", (string?)await query.ExecuteScalarAsync(Ct));
        }

        AssertConstraint("CK_FormCatalogItems_ValueType_Value",
            await Assert.ThrowsAsync<PostgresException>(() =>
                InsertWithoutValueTypeAsync(sql, tenantId, catalogs[FormCatalogValueType.WholeNumber], 15.5m, null)));
        AssertConstraint("CK_FormCatalogItems_ValueType_Value",
            await Assert.ThrowsAsync<PostgresException>(() =>
                InsertWithoutValueTypeAsync(sql, tenantId, catalogs[FormCatalogValueType.Date], null, null)));
    }

    [Fact]
    public async Task Migration_up_backfills_existing_rows_and_down_restores_previous_schema_without_data_loss()
    {
        await using var isolated = new ApiFactory { BackgroundJobs = false, ManualDispatch = true };
        await isolated.InitializeAsync();
        using var _ = isolated.CreateClient();

        var (tenantId, catalogs) = await SeedCatalogsAsync(isolated, Ct);
        await using var scope = isolated.Services.CreateAsyncScope();
        await using var context = CreateOwnerContext(isolated.AdminConnectionString, scope.ServiceProvider);
        var migrator = context.GetService<IMigrator>();
        var applied = (await context.Database.GetAppliedMigrationsAsync(Ct)).ToArray();
        var targetIndex = Array.IndexOf(applied, CurrentMigration);
        Assert.True(targetIndex > 0, $"Migration {CurrentMigration} was not found in applied migrations.");
        var previousMigration = applied[targetIndex - 1];

        await CatalogHistoryRollback.ForgetAsync(isolated.AdminConnectionString, Ct);
        await migrator.MigrateAsync(previousMigration, Ct);

        await using (var oldSchemaSql = await RuntimeRoleConnection.OpenAsync(isolated.RuntimeConnectionString, tenantId, Ct))
        {
            await InsertWithoutValueTypeAsync(oldSchemaSql, tenantId, catalogs[FormCatalogValueType.Text], null, null);
            await InsertWithoutValueTypeAsync(oldSchemaSql, tenantId, catalogs[FormCatalogValueType.WholeNumber], 7m, null);
            await InsertWithoutValueTypeAsync(oldSchemaSql, tenantId, catalogs[FormCatalogValueType.DecimalNumber], 7.25m, null);
            await InsertWithoutValueTypeAsync(oldSchemaSql, tenantId, catalogs[FormCatalogValueType.Date], null, new DateOnly(2026, 7, 4));
        }

        await migrator.MigrateAsync(CurrentMigration, Ct);

        await using (var newSchemaSql = await RuntimeRoleConnection.OpenAsync(isolated.RuntimeConnectionString, tenantId, Ct))
        {
            await using var checkBackfill = new NpgsqlCommand("""
                SELECT count(*) FROM tenant."FormCatalogItems" i
                JOIN tenant."FormCatalogs" c ON c."TenantId" = i."TenantId" AND c."Id" = i."CatalogId"
                WHERE i."TenantId" = @tenant AND i."ValueType" = c."ValueType"
                """, newSchemaSql);
            checkBackfill.Parameters.AddWithValue("tenant", tenantId);
            Assert.Equal(4L, Convert.ToInt64(await checkBackfill.ExecuteScalarAsync(Ct), CultureInfo.InvariantCulture));

            AssertConstraint("CK_FormCatalogItems_ValueType_Value",
                await Assert.ThrowsAsync<PostgresException>(() =>
                    InsertWithoutValueTypeAsync(newSchemaSql, tenantId, catalogs[FormCatalogValueType.WholeNumber], 2.5m, null)));
        }

        await migrator.MigrateAsync(previousMigration, Ct);

        await using (var revertedSql = await RuntimeRoleConnection.OpenAsync(isolated.RuntimeConnectionString, tenantId, Ct))
        {
            await using var verifyColumnGone = new NpgsqlCommand("""
                SELECT count(*) FROM information_schema.columns
                WHERE table_schema = 'tenant' AND table_name = 'FormCatalogItems' AND column_name = 'ValueType'
                """, revertedSql);
            Assert.Equal(0L, Convert.ToInt64(await verifyColumnGone.ExecuteScalarAsync(Ct), CultureInfo.InvariantCulture));

            await using var verifyDataIntact = new NpgsqlCommand(
                """SELECT count(*) FROM tenant."FormCatalogItems" WHERE "TenantId" = @tenant""", revertedSql);
            verifyDataIntact.Parameters.AddWithValue("tenant", tenantId);
            Assert.Equal(4L, Convert.ToInt64(await verifyDataIntact.ExecuteScalarAsync(Ct), CultureInfo.InvariantCulture));
        }

        await migrator.MigrateAsync(applied[^1], Ct);
    }

    private static void AssertConstraint(string expectedConstraint, PostgresException exception)
    {
        Assert.Equal(PostgresErrorCodes.CheckViolation, exception.SqlState);
        Assert.Equal(expectedConstraint, exception.ConstraintName);
    }

    private static async Task<(Guid TenantId, Dictionary<FormCatalogValueType, Guid> Catalogs)> SeedCatalogsAsync(
        ApiFactory factory, CancellationToken ct)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var tenantScope = scope.ServiceProvider.GetRequiredService<ITenantScope>();
        var tenant = Tenant.CreateBusiness("Catalog Constraints " + Guid.NewGuid().ToString("N")[..8], requiresApproval: false);
        await unitOfWork.ExecuteInTransactionAsync(async _ =>
        {
            context.Tenants.Add(tenant);
            return await Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, ct);

        var catalogs = new Dictionary<FormCatalogValueType, Guid>();
        using var entered = tenantScope.Enter(tenant.Id);
        await unitOfWork.ExecuteInTransactionAsync(async _ =>
        {
            foreach (var valueType in Enum.GetValues<FormCatalogValueType>())
            {
                var catalog = FormCatalog.CreateManual($"Cat {valueType}", null, valueType);
                context.Set<FormCatalog>().Add(catalog);
                catalogs[valueType] = catalog.Id;
            }
            return await Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, ct);
        return (tenant.Id, catalogs);
    }

    private static ApplicationDbContext CreateOwnerContext(string adminConnectionString, IServiceProvider services)
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseNpgsql(adminConnectionString);
        options.UseOpenIddict<Guid>();
        return new ApplicationDbContext(options.Options,
            services.GetRequiredService<ITenantContext>(),
            services.GetServices<IPersistenceModelContributor>());
    }

    private async Task<Guid> InsertItemAsync(NpgsqlConnection sql, Guid tenantId, Guid catalogId, string valueType,
        decimal? numberValue, DateOnly? dateValue, bool isActive = true)
    {
        var id = Guid.CreateVersion7();
        var code = "op_" + Guid.NewGuid().ToString("N")[..8];
        var position = Interlocked.Increment(ref _nextPosition);
        await using var command = new NpgsqlCommand("""
            INSERT INTO tenant."FormCatalogItems"
                ("TenantId", "Id", "CatalogId", "ValueType", "CreatedAtUtc", "Code", "CodeNormalized", "Text", "NumberValue", "DateValue", "Position", "IsActive")
            VALUES
                (@tenant, @id, @catalog, @valueType, @now, @code, @code, @code, @number, @date, @position, @active)
            """, sql);
        command.Parameters.AddWithValue("tenant", tenantId);
        command.Parameters.AddWithValue("id", id);
        command.Parameters.AddWithValue("catalog", catalogId);
        command.Parameters.AddWithValue("valueType", valueType);
        command.Parameters.AddWithValue("now", TimeProvider.System.GetUtcNow().UtcDateTime);
        command.Parameters.AddWithValue("code", code);
        command.Parameters.AddWithValue("number", (object?)numberValue ?? DBNull.Value);
        command.Parameters.AddWithValue("date", (object?)dateValue ?? DBNull.Value);
        command.Parameters.AddWithValue("position", position);
        command.Parameters.AddWithValue("active", isActive);
        await command.ExecuteNonQueryAsync(Ct);
        return id;
    }

    private static async Task SetNumberToNaNAsync(NpgsqlConnection sql, Guid itemId)
    {
        await using var command = new NpgsqlCommand("""UPDATE tenant."FormCatalogItems" SET "NumberValue" = 'NaN'::numeric WHERE "Id" = @id""", sql);
        command.Parameters.AddWithValue("id", itemId);
        Assert.Equal(1, await command.ExecuteNonQueryAsync(Ct));
    }

    private async Task<Guid> InsertWithoutValueTypeAsync(NpgsqlConnection sql, Guid tenantId, Guid catalogId,
        decimal? numberValue, DateOnly? dateValue)
    {
        var id = Guid.CreateVersion7();
        var code = "v1_" + Guid.NewGuid().ToString("N")[..8];
        var position = Interlocked.Increment(ref _nextPosition);
        await using var command = new NpgsqlCommand("""
            INSERT INTO tenant."FormCatalogItems"
                ("TenantId", "Id", "CatalogId", "CreatedAtUtc", "Code", "CodeNormalized", "Text", "NumberValue", "DateValue", "Position", "IsActive")
            VALUES
                (@tenant, @id, @catalog, @now, @code, @code, @code, @number, @date, @position, true)
            """, sql);
        command.Parameters.AddWithValue("tenant", tenantId);
        command.Parameters.AddWithValue("id", id);
        command.Parameters.AddWithValue("catalog", catalogId);
        command.Parameters.AddWithValue("now", TimeProvider.System.GetUtcNow().UtcDateTime);
        command.Parameters.AddWithValue("code", code);
        command.Parameters.AddWithValue("number", (object?)numberValue ?? DBNull.Value);
        command.Parameters.AddWithValue("date", (object?)dateValue ?? DBNull.Value);
        command.Parameters.AddWithValue("position", position);
        await command.ExecuteNonQueryAsync(Ct);
        return id;
    }
}

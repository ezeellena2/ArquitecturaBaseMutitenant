using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

public sealed class FormWorkflowMigrationTests
{
    private const string Before = "20261212141500_SystemRoleFormRulesPermissions";
    private const string Workflow = "20261212141900_FormActionWakeupDiscovery";

    [Fact]
    public async Task Rollback_preserves_a_legacy_record_and_refuses_history_or_shared_files_before_changing_indexes()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = new ApiFactory { ManualDispatch = true };
        await factory.InitializeAsync();
        var tenant = Guid.CreateVersion7();
        var ownerId = Guid.CreateVersion7();
        var formId = Guid.CreateVersion7();
        var recordId = Guid.CreateVersion7();
        var nowUtc = TimeProvider.System.GetUtcNow().UtcDateTime;

        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(factory.AdminConnectionString);
        options.UseOpenIddict<Guid>();
        await using var db = new ApplicationDbContext(options.Options, new TenantContext());
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync(Before, ct);
        await SeedPreviousRecordAsync(db, tenant, ownerId, formId, recordId, nowUtc, ct);
        await migrator.MigrateAsync(Workflow, ct);

        await using var runtime = new NpgsqlConnection(factory.RuntimeConnectionString);
        await runtime.OpenAsync(ct);
        await using (var transaction = await runtime.BeginTransactionAsync(ct))
        {
            await using var enter = new NpgsqlCommand("SELECT set_config('app.tenant_id', @tenant, true)", runtime, transaction);
            enter.Parameters.AddWithValue("tenant", tenant.ToString("D"));
            await enter.ExecuteScalarAsync(ct);
            await using var state = new NpgsqlCommand("""SELECT "State" FROM tenant."FormRecords" WHERE "Id" = @id""", runtime, transaction);
            state.Parameters.AddWithValue("id", recordId);
            Assert.Equal(nameof(FormRecordState.Received), await state.ExecuteScalarAsync(ct));

            await using var revision = new NpgsqlCommand("""
                INSERT INTO tenant."FormRuleSets" ("TenantId", "Id", "DefinitionId", "Revision", "Rules", "Questions", "CreatedAtUtc", "CreatedByUserId")
                VALUES (@tenant, @id, @form, 1, '[]'::jsonb, '[]'::jsonb, @now, @owner)
                """, runtime, transaction);
            revision.Parameters.AddWithValue("tenant", tenant);
            revision.Parameters.AddWithValue("id", Guid.CreateVersion7());
            revision.Parameters.AddWithValue("form", formId);
            revision.Parameters.AddWithValue("now", nowUtc);
            revision.Parameters.AddWithValue("owner", ownerId);
            Assert.Equal(1, await revision.ExecuteNonQueryAsync(ct));
            await transaction.CommitAsync(ct);
        }

        await using var hidden = new NpgsqlCommand("SELECT count(*) FROM tenant.\"FormRuleSets\"", runtime);
        Assert.Equal(0L, await hidden.ExecuteScalarAsync(ct));

        await AssertRollbackHasNoEffectsAsync(db, migrator, runtime, ct);
        await ReplaceRuleHistoryWithSharedAttachmentAsync(db, tenant, recordId, nowUtc, ct);
        await AssertRollbackHasNoEffectsAsync(db, migrator, runtime, ct);
    }

    private static async Task AssertRollbackHasNoEffectsAsync(ApplicationDbContext db, IMigrator migrator, NpgsqlConnection runtime,
        CancellationToken ct)
    {
        var applied = (await db.Database.GetAppliedMigrationsAsync(ct)).ToArray();
        var refused = await Assert.ThrowsAsync<PostgresException>(() => migrator.MigrateAsync(Before, ct));
        Assert.Equal(PostgresErrorCodes.RaiseException, refused.SqlState);
        Assert.Equal(applied, (await db.Database.GetAppliedMigrationsAsync(ct)).ToArray());

        await using var active = new NpgsqlCommand("""
            SELECT to_regclass('tenant."IX_FormRecords_TenantId_DefinitionId_Number"') IS NULL
                AND to_regclass('tenant."IX_FormRecordFiles_TenantId_FileId"') IS NULL
                AND to_regprocedure('tenant.list_organizations_with_pending_form_actions(timestamptz,timestamptz,smallint[],integer)') IS NOT NULL
                AND (SELECT count(*) FROM pg_catalog.pg_index WHERE indisvalid AND indexrelid IN (
                    to_regclass('tenant."IX_FormRecords_CurrentNumber"'),
                    to_regclass('tenant."IX_FormRecordFiles_TenantId_FileId_RecordId"'),
                    to_regclass('tenant."IX_FormActionExecutions_StalledNoticeReady"'))) = 3;
            """, runtime);
        Assert.Equal(true, await active.ExecuteScalarAsync(ct));
    }

    private static async Task ReplaceRuleHistoryWithSharedAttachmentAsync(ApplicationDbContext db, Guid tenantId, Guid recordId,
        DateTime nowUtc, CancellationToken ct)
    {
        var secondId = Guid.CreateVersion7();
        var fieldId = Guid.CreateVersion7();
        var fileId = Guid.CreateVersion7();
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.tenant_id', {tenantId.ToString("D")}, true)", ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            DELETE FROM tenant."FormRuleSets" WHERE "TenantId" = {tenantId};
            INSERT INTO tenant."FormRecords" ("TenantId", "Id", "DefinitionId", "VersionId", "Number", "SourceKey", "Channel", "RespondentKind", "RespondentUserId", "RespondentCompanyIds", "SubmittedAtUtc", "CreatedAtUtc")
            SELECT "TenantId", {secondId}, "DefinitionId", "VersionId", 2, 'web:second', "Channel", "RespondentKind", "RespondentUserId", "RespondentCompanyIds", {nowUtc}, {nowUtc}
            FROM tenant."FormRecords" WHERE "TenantId" = {tenantId} AND "Id" = {recordId};
            INSERT INTO tenant."StoredFiles" ("TenantId", "Id", "Use", "StorageKey", "FileName", "MediaType", "ByteLength", "Sha256", "CreatedAtUtc")
            VALUES ({tenantId}, {fileId}, 'forms:record', {fileId.ToString("N")}, {new byte[] { 0 }}, 'application/pdf', 1, {new string('a', 64)}, {nowUtc});
            INSERT INTO tenant."FormRecordFiles" ("TenantId", "RecordId", "FieldId", "Position", "FileId")
            VALUES ({tenantId}, {recordId}, {fieldId}, 0, {fileId}), ({tenantId}, {secondId}, {fieldId}, 0, {fileId});
            """, ct);
        await transaction.CommitAsync(ct);
    }

    private static async Task SeedPreviousRecordAsync(ApplicationDbContext db, Guid tenantId, Guid ownerId, Guid formId, Guid recordId,
        DateTime nowUtc, CancellationToken ct)
    {
        var versionId = Guid.CreateVersion7();
        const string draft = """{"questions":[]}""";
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.tenant_id', {tenantId.ToString("D")}, true)", ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO platform."Tenants" ("Id", "Name", "Kind", "Status", "RegistrationSource")
            VALUES ({tenantId}, 'Migración de reglas', 'Business', 'Active', 'Platform');
            INSERT INTO tenant."FormDefinitions" ("TenantId", "Id", "Name", "Prefix", "Audience", "Draft", "CreatedAtUtc")
            VALUES ({tenantId}, {formId}, 'Visita', 'VIS', 'Employees', CAST({draft} AS jsonb), {nowUtc});
            INSERT INTO tenant."FormVersions" ("TenantId", "Id", "DefinitionId", "Number", "Name", "Audience", "Questions", "SubmitLabel", "ContentHash", "CreatedAtUtc", "CreatedByUserId")
            VALUES ({tenantId}, {versionId}, {formId}, 1, 'Visita', 'Employees', '[]'::jsonb, 'Enviar', 'test', {nowUtc}, {ownerId});
            INSERT INTO tenant."FormRecords" ("TenantId", "Id", "DefinitionId", "VersionId", "Number", "SourceKey", "Channel", "RespondentKind", "RespondentUserId", "RespondentCompanyIds", "SubmittedAtUtc", "CreatedAtUtc")
            VALUES ({tenantId}, {recordId}, {formId}, {versionId}, 1, 'web:test', 'web', 'Member', {ownerId}, ARRAY[]::uuid[], {nowUtc}, {nowUtc});
            """, ct);
        await transaction.CommitAsync(ct);
    }
}

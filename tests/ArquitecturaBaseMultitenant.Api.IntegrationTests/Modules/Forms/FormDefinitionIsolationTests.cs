using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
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
using FormsUniqueKeys = ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence.UniqueKeys;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

/// <summary>
/// Persistencia, RLS forzada, restricciones únicas y de integridad e ida y vuelta de la migración de formularios (E14, B1, §3 y §10).
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class FormDefinitionIsolationTests(ApiFactory factory)
{
    private static readonly DateTime NowUtc = new(2026, 12, 3, 15, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task Every_private_form_table_enforces_rls_across_organizations_and_blocks_anonymous_runtime_queries()
    {
        var ct = TestContext.Current.CancellationToken;
        var (ownerA, tenantA) = await OrganizationAsync(ct);
        var (ownerB, tenantB) = await OrganizationAsync(ct);

        var idA = await SeedFullFormAggregateAsync(factory, tenantA, ownerA, "VIS", ct);
        var idB = await SeedFullFormAggregateAsync(factory, tenantB, ownerB, "VIS", ct);

        string[] tenantTables =
        [
            "FormDefinitions",
            "FormDefinitionStates",
            "FormVersions",
            "FormPublications",
            "FormRecords",
            "FormRecordValues",
        ];

        await using var runtime = new NpgsqlConnection(factory.RuntimeConnectionString);
        await runtime.OpenAsync(ct);

        foreach (var table in tenantTables)
        {
            Assert.Equal(1L, await CountRowsAsTenantAsync(runtime, tenantA, table, ct));
            Assert.Equal(1L, await CountRowsAsTenantAsync(runtime, tenantB, table, ct));
            Assert.Equal(0L, await CountRowsAsTenantAsync(runtime, null, table, ct));
        }

        // Por EF con ITenantScope, cada organización ve únicamente su propio formulario.
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using (services.GetRequiredService<ITenantScope>().Enter(tenantA))
        {
            var db = services.GetRequiredService<ApplicationDbContext>();
            var visible = await db.Set<FormDefinition>().AsNoTracking().Select(form => form.Id).ToListAsync(ct);
            Assert.Equal([idA], visible);
        }

        using (services.GetRequiredService<ITenantScope>().Enter(tenantB))
        {
            var db = services.GetRequiredService<ApplicationDbContext>();
            var visible = await db.Set<FormDefinition>().AsNoTracking().Select(form => form.Id).ToListAsync(ct);
            Assert.Equal([idB], visible);
        }
    }

    [Fact]
    public async Task Unique_keys_and_check_constraints_protect_prefixes_open_publications_and_record_values()
    {
        var ct = TestContext.Current.CancellationToken;
        var (owner, tenantId) = await OrganizationAsync(ct);
        var definitionId = await SeedFullFormAggregateAsync(factory, tenantId, owner, "UNQ", ct);

        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var uow = services.GetRequiredService<IUnitOfWork>();

        // Un formulario recién creado sin versión publicada guarda su FormDefinitionState con ActiveVersionId en null.
        var draftSaved = await uow.ExecuteInTransactionAsync(_ =>
        {
            var db = services.GetRequiredService<ApplicationDbContext>();
            var draftOnly = FormDefinition.Create("Borrador puro", "BOR", FormAudience.Employees, "", [], []).Value;
            db.Add(draftOnly);
            db.Add(FormDefinitionState.Create(draftOnly.Id));
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, ct);
        Assert.True(draftSaved.IsSuccess);

        // Mismo prefijo en la misma organización choca con UniqueKeys.FormPrefix.
        var duplicatePrefix = await Assert.ThrowsAsync<UniqueConstraintViolationException>(() =>
            uow.ExecuteInTransactionAsync(_ =>
            {
                var db = services.GetRequiredService<ApplicationDbContext>();
                var duplicate = FormDefinition.Create("Otro", "UNQ", FormAudience.Both, "Enviar", [], []).Value;
                db.Add(duplicate);
                db.Add(FormDefinitionState.Create(duplicate.Id));
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, ct));
        Assert.Equal(FormsUniqueKeys.FormPrefix, duplicatePrefix.ConstraintName);

        // Una segunda publicación abierta sobre la misma definición choca con UniqueKeys.FormPublicationOpen,
        // después de que la primera del seed quedó Published y se abrió una nueva en Accepted.
        Guid openVersionId = Guid.Empty;
        await uow.ExecuteInTransactionAsync(async _ =>
        {
            var db = services.GetRequiredService<ApplicationDbContext>();
            var definition = await db.Set<FormDefinition>().SingleAsync(d => d.Id == definitionId, ct);
            var v2 = FormVersion.Seal(definition, 2, owner, NowUtc.AddMinutes(1)).Value;
            var v3 = FormVersion.Seal(definition, 3, owner, NowUtc.AddMinutes(2)).Value;
            openVersionId = v3.Id;
            db.Add(v2);
            db.Add(v3);
            db.Add(FormPublication.Create(definitionId, v2.Id, owner, NowUtc.AddMinutes(1)));
            return Result.Success();
        }, CommitPolicy.OnSuccess, ct);

        await using var scope2 = factory.Services.CreateAsyncScope();
        var services2 = scope2.ServiceProvider;
        using var tenant2 = services2.GetRequiredService<ITenantScope>().Enter(tenantId);
        var duplicateOpen = await Assert.ThrowsAsync<UniqueConstraintViolationException>(() =>
            services2.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
            {
                var db = services2.GetRequiredService<ApplicationDbContext>();
                db.Add(FormPublication.Create(definitionId, openVersionId, owner, NowUtc.AddMinutes(3)));
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, ct));
        Assert.Equal(FormsUniqueKeys.FormPublicationOpen, duplicateOpen.ConstraintName);

        // El CHECK de FormRecordValues rechaza una fila con dos valores o sin ninguno.
        await using var runtime = new NpgsqlConnection(factory.RuntimeConnectionString);
        await runtime.OpenAsync(ct);
        await EnterTenantAsync(runtime, tenantId, ct);
        Guid recordId;
        await using (var findRecord = new NpgsqlCommand("""SELECT "Id" FROM tenant."FormRecords" LIMIT 1""", runtime))
            recordId = (Guid)(await findRecord.ExecuteScalarAsync(ct))!;

        await using var invalidCheck = new NpgsqlCommand("""
            INSERT INTO tenant."FormRecordValues" ("TenantId", "RecordId", "FieldId", "Position", "Type", "TextValue", "BoolValue")
            VALUES (@tenant, @record, gen_random_uuid(), 0, 'ShortText', 'dos', true)
            """, runtime);
        invalidCheck.Parameters.AddWithValue("tenant", tenantId);
        invalidCheck.Parameters.AddWithValue("record", recordId);
        var checkError = await Assert.ThrowsAsync<PostgresException>(() => invalidCheck.ExecuteNonQueryAsync(ct));
        Assert.Equal(PostgresErrorCodes.CheckViolation, checkError.SqlState);
    }

    [Fact]
    public async Task Row_values_are_private_and_an_empty_item_still_counts_in_the_block()
    {
        var ct = TestContext.Current.CancellationToken;
        var (ownerA, tenantA) = await OrganizationAsync(ct);
        var (_, tenantB) = await OrganizationAsync(ct);
        var formId = await SeedFullFormAggregateAsync(factory, tenantA, ownerA, "ROW", ct);

        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantA);
        var blockId = Guid.NewGuid();
        var fieldId = Guid.NewGuid();
        var catalogId = Guid.NewGuid();
        var choiceId = Guid.NewGuid();
        var db = services.GetRequiredService<ApplicationDbContext>();
        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async _ =>
        {
            var record = await db.Set<FormRecord>().SingleAsync(row => row.DefinitionId == formId, ct);
            record.SetHiddenFields([fieldId]);
            db.Add(FormRecordValue.ForRows(record.Id, blockId, 2));
            var value = FormRecordValue.ForChoice(record.Id, fieldId, FormQuestionType.Choice, 0, choiceId, "Tubo", catalogId);
            db.Add(FormRecordRowValue.From(blockId, 1, value));
            return Result.Success();
        }, CommitPolicy.OnSuccess, ct);

        Assert.Equal(2m, await db.Set<FormRecordValue>().Where(value => value.FieldId == blockId).Select(value => value.NumberValue).SingleAsync(ct));
        var stored = await db.Set<FormRecordRowValue>().AsNoTracking().SingleAsync(ct);
        Assert.Equal((short)1, stored.RowPosition);
        Assert.Equal(choiceId, stored.ChoiceId);
        var hidden = await db.Set<FormRecord>().Where(row => row.DefinitionId == formId).Select(row => row.HiddenFieldIds).SingleAsync(ct);
        Assert.Equal([fieldId], hidden);

        var formReader = services.GetRequiredService<Application.Modules.Forms.Interfaces.Persistence.IFormReader>();
        Assert.Equal([choiceId], await formReader.ListCatalogItemsUsedByRecordsAsync(catalogId, [choiceId], ct));

        Assert.True(await RlsForcedAsync(factory, "FormRecordRowValues", ct));
        await using var runtime = new NpgsqlConnection(factory.RuntimeConnectionString);
        await runtime.OpenAsync(ct);
        Assert.Equal(1L, await CountRowsAsTenantAsync(runtime, tenantA, "FormRecordRowValues", ct));
        Assert.Equal(0L, await CountRowsAsTenantAsync(runtime, tenantB, "FormRecordRowValues", ct));
        Assert.Equal(0L, await CountRowsAsTenantAsync(runtime, null, "FormRecordRowValues", ct));

        await EnterTenantAsync(runtime, tenantA, ct);
        await using var invalidCurrency = new NpgsqlCommand("""
            INSERT INTO tenant."FormRecordValues" ("TenantId", "RecordId", "FieldId", "Position", "Type", "TextValue", "Currency")
            VALUES (@tenant, @record, gen_random_uuid(), 0, 'Calculation', 'texto', 'USD')
            """, runtime);
        invalidCurrency.Parameters.AddWithValue("tenant", tenantA);
        invalidCurrency.Parameters.AddWithValue("record", stored.RecordId);
        var rejected = await Assert.ThrowsAsync<PostgresException>(() => invalidCurrency.ExecuteNonQueryAsync(ct));
        Assert.Equal(PostgresErrorCodes.CheckViolation, rejected.SqlState);
        Assert.Equal("CK_FormRecordValues_LogicValue", rejected.ConstraintName);
    }

    [Fact]
    public async Task Migration_down_refuses_to_lose_a_form_and_roundtrips_cleanly_when_empty()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var isolated = ApiFactory.ForMigrationBeforeBankEntities();
        await isolated.InitializeAsync();
        using var client = isolated.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var owner = await AccountJourney.RegisterAsync(isolated, client, ct);
        var tenantId = await OrganizationJourney.StageAsync(isolated, owner, "Migración de formularios " + Guid.NewGuid().ToString("N")[..8], ct);
        var definitionId = await SeedFullFormAggregateAsync(isolated, tenantId, owner.UserId, "MIG", ct);

        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(isolated.AdminConnectionString);
        options.UseOpenIddict<Guid>();
        await using var db = new ApplicationDbContext(options.Options, new NoTenant());
        var migrations = db.Database.GetMigrations().ToArray();
        var target = Assert.Single(migrations, name => name.EndsWith("_FormDefinitions", StringComparison.Ordinal));
        var before = migrations[Array.IndexOf(migrations, target) - 1];
        var migrator = db.GetService<IMigrator>();

        // Con un formulario guardado, el Down se niega antes de borrar nada y conserva la RLS forzada.
        var refused = await Assert.ThrowsAsync<PostgresException>(() => migrator.MigrateAsync(before, ct));
        Assert.Equal(PostgresErrorCodes.RaiseException, refused.SqlState);
        Assert.Equal("A form definition cannot be represented by the previous schema.", refused.MessageText);
        Assert.Contains(target, await db.Database.GetAppliedMigrationsAsync(ct));
        Assert.True(await RlsForcedAsync(isolated, "FormDefinitions", ct));

        // Sin formularios (aunque queden filas técnicas en FormPublicationWorks y FormMetaCallCounters), baja y vuelve a subir.
        await ClearTenantFormsAsync(isolated, tenantId, definitionId, ct);
        await migrator.MigrateAsync(before, ct);
        Assert.DoesNotContain(target, await db.Database.GetAppliedMigrationsAsync(ct));

        await migrator.MigrateAsync(target, ct);
        Assert.Contains(target, await db.Database.GetAppliedMigrationsAsync(ct));
        foreach (var table in new[] { "FormDefinitions", "FormDefinitionStates", "FormVersions", "FormPublications", "FormRecords", "FormRecordValues" })
            Assert.True(await RlsForcedAsync(isolated, table, ct), table);
        Assert.False(db.Database.HasPendingModelChanges());
    }

    private async Task<(Guid OwnerUserId, Guid TenantId)> OrganizationAsync(CancellationToken ct)
    {
        using var client = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var owner = await AccountJourney.RegisterAsync(factory, client, ct);
        var tenantId = await OrganizationJourney.StageAsync(factory, owner, "Formularios " + Guid.NewGuid().ToString("N")[..8], ct);
        return (owner.UserId, tenantId);
    }

    private static async Task<Guid> SeedFullFormAggregateAsync(ApiFactory host, Guid tenantId, Guid ownerUserId, string prefix, CancellationToken ct)
    {
        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var actor = services.GetRequiredService<IExecutionActorScope>().Enter(
            new Application.Models.Request.ExecutionActor(ownerUserId, Domain.Users.Access.Business, tenantId, "es-AR",
                "America/Argentina/Buenos_Aires")
            { TenantKind = TenantKind.Business });

        var definition = FormDefinition.Create("Visita a cliente", prefix, FormAudience.Both, "Enviar",
            [new FormDraftQuestionInput(null, FormQuestionType.ShortText, "Observación", null, true, 80, null, null, null, null, null, [])],
            []).Value;
        var state = FormDefinitionState.Create(definition.Id);
        state.LockPrefix(NowUtc);
        var version = FormVersion.Seal(definition, 1, ownerUserId, NowUtc).Value;
        var publication = FormPublication.Create(definition.Id, version.Id, ownerUserId, NowUtc);
        Assert.True(publication.BeginPreparing().IsSuccess);
        Assert.True(publication.PublishAndActivate(state, NowUtc).IsSuccess);
        var work = FormPublicationWork.Create(publication.Id, tenantId, ownerUserId, "es-AR", "America/Argentina/Buenos_Aires");
        work.Complete();
        var counter = FormMetaCallCounter.Create(tenantId, new DateTime(2026, 12, 3, 15, 0, 0, DateTimeKind.Utc));
        var recordNumber = state.IssueNextNumber();
        var record = FormRecord.CreateMember(definition.Id, version.Id, recordNumber, $"whatsapp:{Guid.CreateVersion7():N}",
            "whatsapp", ownerUserId, [], NowUtc, NowUtc);
        var fieldId = Assert.Single(version.ReadQuestions()).FieldId;
        var recordValue = FormRecordValue.ForText(record.Id, fieldId, FormQuestionType.ShortText, "Todo en orden");

        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            var db = services.GetRequiredService<ApplicationDbContext>();
            db.Add(definition);
            db.Add(version);
            db.Add(state);
            db.Add(publication);
            db.Add(work);
            db.Add(counter);
            db.Add(record);
            db.Add(recordValue);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, ct);
        Assert.True(saved.IsSuccess);
        return definition.Id;
    }

    private static async Task ClearTenantFormsAsync(ApiFactory host, Guid tenantId, Guid definitionId, CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(host.AdminConnectionString);
        await connection.OpenAsync(ct);
        await EnterTenantAsync(connection, tenantId, ct);
        foreach (var sql in new[]
        {
            """DELETE FROM tenant."FormRecordValues" WHERE "TenantId" = @tenant""",
            """DELETE FROM tenant."FormRecords" WHERE "DefinitionId" = @id""",
            """DELETE FROM tenant."FormPublications" WHERE "DefinitionId" = @id""",
            """DELETE FROM tenant."FormDefinitionStates" WHERE "DefinitionId" = @id""",
            """DELETE FROM tenant."FormVersions" WHERE "DefinitionId" = @id""",
            """DELETE FROM tenant."FormDefinitions" WHERE "Id" = @id""",
        })
        {
            await using var cmd = new NpgsqlCommand(sql, connection);
            cmd.Parameters.AddWithValue("tenant", tenantId);
            cmd.Parameters.AddWithValue("id", definitionId);
            await cmd.ExecuteNonQueryAsync(ct);
        }
    }

    private static async Task<long> CountRowsAsTenantAsync(NpgsqlConnection connection, Guid? tenantId, string table, CancellationToken ct)
    {
        await EnterTenantAsync(connection, tenantId, ct);
        await using var command = new NpgsqlCommand($"SELECT count(*) FROM tenant.\"{table}\"", connection);
        return Convert.ToInt64(await command.ExecuteScalarAsync(ct), System.Globalization.CultureInfo.InvariantCulture);
    }

    private static async Task EnterTenantAsync(NpgsqlConnection connection, Guid? tenantId, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand("SELECT set_config('app.tenant_id', @tenant, false)", connection);
        command.Parameters.AddWithValue("tenant", tenantId?.ToString() ?? string.Empty);
        await command.ExecuteNonQueryAsync(ct);
    }

    private static async Task<bool> RlsForcedAsync(ApiFactory host, string table, CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(host.AdminConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new NpgsqlCommand($"SELECT relforcerowsecurity FROM pg_class WHERE oid = 'tenant.\"{table}\"'::regclass", connection);
        return (bool)(await command.ExecuteScalarAsync(ct))!;
    }

    private sealed class NoTenant : ITenantContext
    {
        public Guid? TenantId => null;
        public TenantKind? TenantKind => null;
        public Guid RequiredTenantId => throw new InvalidOperationException("No tenant.");
    }
}

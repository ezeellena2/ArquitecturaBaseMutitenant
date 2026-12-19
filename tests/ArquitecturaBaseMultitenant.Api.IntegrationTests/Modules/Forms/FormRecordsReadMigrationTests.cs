using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using SchemaMigrations = ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

/// <summary>
/// E15 (B2, §Datos): aislamiento RLS y trigger <c>prevent_tenant_change</c> en <c>FormDashboardSettings</c> y
/// <c>FormRecordCatalogFields</c>, relleno idempotente de campos sellados de catálogo, preservación de barreras <c>Catalogs</c>,
/// guarda en <c>Down</c> ante ajustes guardados o barreras <c>Records</c>, creación concurrente de todos los índices de lectura y
/// una clave única válida en la barrera en cada reintento y en cada paso de la vuelta atrás.
/// </summary>
public sealed class FormRecordsReadMigrationTests
{
    private const string BeforeRead = "20261204043800_WhatsAppFormCards";
    private const string ReadMigration = "20261204142606_FormRecordsRead";
    private const string IndexesMigration = "20261204142852_FormRecordsReadIndexes";
    private const string DropUserKeyMigration = "20261204143000_FormWorkLeasesDropUserKey";
    private const string RolesMigration = "20261204143110_SystemRoleFormRecordsExport";
    private const string LaneKey = "IX_FormWorkLeases_TenantId_UserId_Lane";
    private const string UserKey = "IX_FormWorkLeases_TenantId_UserId";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Rls_isolates_dashboard_settings_and_catalog_fields_across_organizations_and_blocks_tenant_change()
    {
        await using var isolated = new ApiFactory();
        await isolated.InitializeAsync();

        var (clientA, tenantA, ownerA) = await FormsTestData.BusinessAsync(isolated, "RLS Respuestas A");
        var (clientB, tenantB, ownerB) = await FormsTestData.BusinessAsync(isolated, "RLS Respuestas B");
        using var _a = clientA;
        using var _b = clientB;

        var formA = await CreateFormDefinitionAsync(clientA, "Parte A", "PRA");
        var formB = await CreateFormDefinitionAsync(clientB, "Parte B", "PRB");

        await SeedTenantRowsAsync(isolated, tenantA, ownerA, formA, "cuit_a", "CUIT A");
        await SeedTenantRowsAsync(isolated, tenantB, ownerB, formB, "cuit_b", "CUIT B");

        await using var runtime = new NpgsqlConnection(isolated.RuntimeConnectionString);
        await runtime.OpenAsync(Ct);

        foreach (var table in new[] { "FormDashboardSettings", "FormRecordCatalogFields" })
        {
            Assert.Equal(1L, await CountRowsAsTenantAsync(runtime, tenantA, table));
            Assert.Equal(1L, await CountRowsAsTenantAsync(runtime, tenantB, table));
            Assert.Equal(0L, await CountRowsAsTenantAsync(runtime, null, table));
        }

        // El trigger prevent_tenant_change bloquea cambiar TenantId incluso con privilegios de administrador bajo el alcance actual.
        await using var admin = new NpgsqlConnection(isolated.AdminConnectionString);
        await admin.OpenAsync(Ct);
        foreach (var table in new[] { "FormDashboardSettings", "FormRecordCatalogFields" })
        {
            await using var tx = await admin.BeginTransactionAsync(Ct);
            await using (var enter = new NpgsqlCommand("SELECT set_config('app.tenant_id', @tenant, true)", admin, tx))
            {
                enter.Parameters.AddWithValue("tenant", tenantA.ToString("D"));
                await enter.ExecuteNonQueryAsync(Ct);
            }

            await using var changeTenant = new NpgsqlCommand(
                $"UPDATE tenant.\"{table}\" SET \"TenantId\" = @other WHERE \"TenantId\" = @current",
                admin,
                tx);
            changeTenant.Parameters.AddWithValue("other", tenantB);
            changeTenant.Parameters.AddWithValue("current", tenantA);
            await Assert.ThrowsAsync<PostgresException>(() => changeTenant.ExecuteNonQueryAsync(Ct));
            await tx.RollbackAsync(Ct);
        }
    }

    [Fact]
    public async Task Migration_backfills_sealed_catalog_fields_preserves_catalog_leases_guards_down_and_creates_read_indexes()
    {
        await using var isolated = ApiFactory.ForMigrationBeforeBankEntities();
        await isolated.InitializeAsync();

        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(isolated, "Migración E15");
        using var clientGuard = client;

        var (formId, fieldId) = await CaptureResponseWithCatalogFieldsAsync(isolated, client, tenantId, ownerId);

        // Insertamos una barrera en Catalogs, una en Records y un ajuste personal de tablero.
        var catalogLeaseUser = Guid.NewGuid();
        var recordLeaseUser = Guid.NewGuid();
        await ExecuteInTenantAsync(
            isolated,
            tenantId,
            """
            INSERT INTO tenant."FormWorkLeases" ("Id", "TenantId", "UserId", "Kind", "ExpiresAtUtc")
            VALUES (@id, @tenant, @user, 'Export', now() + interval '2 minutes')
            """,
            ("id", Guid.CreateVersion7()),
            ("tenant", tenantId),
            ("user", catalogLeaseUser));
        await ExecuteInTenantAsync(
            isolated,
            tenantId,
            """
            INSERT INTO tenant."FormWorkLeases" ("Id", "TenantId", "UserId", "Lane", "Kind", "ExpiresAtUtc")
            VALUES (@id, @tenant, @user, 'Records', 'RecordExport', now() + interval '2 minutes')
            """,
            ("id", Guid.CreateVersion7()),
            ("tenant", tenantId),
            ("user", recordLeaseUser));
        await SeedDashboardSettingsOnlyAsync(isolated, tenantId, ownerId, formId);

        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(isolated.AdminConnectionString);
        options.UseOpenIddict<Guid>();
        await using var db = new ApplicationDbContext(options.Options, new NoTenant());
        var migrator = db.GetService<IMigrator>();

        await CatalogHistoryRollback.ForgetAsync(isolated.AdminConnectionString, Ct);

        // 1. Con ajustes guardados en FormDashboardSettings, el Down se niega y deja RLS forzada intacta.
        await ExecuteInTenantAsync(
            isolated,
            tenantId,
            """DELETE FROM tenant."FormWorkLeases" WHERE "TenantId" = @tenant AND "UserId" = @user""",
            ("tenant", tenantId),
            ("user", recordLeaseUser));
        var refusedBySettings = await Assert.ThrowsAsync<PostgresException>(() => migrator.MigrateAsync(BeforeRead, Ct));
        Assert.Equal(PostgresErrorCodes.RaiseException, refusedBySettings.SqlState);
        await AssertRefusedBeforeAnyDownAsync(isolated, db);
        Assert.True(await RlsForcedAsync(isolated, "FormDashboardSettings"));
        Assert.True(await RlsForcedAsync(isolated, "FormWorkLeases"));

        // 2. Sin ajustes pero con una barrera activa del carril Records, el Down también se niega antes de borrar la columna Lane.
        await ExecuteInTenantAsync(
            isolated,
            tenantId,
            """DELETE FROM tenant."FormDashboardSettings" WHERE "TenantId" = @tenant""",
            ("tenant", tenantId));
        await ExecuteInTenantAsync(
            isolated,
            tenantId,
            """
            INSERT INTO tenant."FormWorkLeases" ("Id", "TenantId", "UserId", "Lane", "Kind", "ExpiresAtUtc")
            VALUES (@id, @tenant, @user, 'Records', 'RecordExport', now() + interval '2 minutes')
            """,
            ("id", Guid.CreateVersion7()),
            ("tenant", tenantId),
            ("user", recordLeaseUser));
        var refusedByLease = await Assert.ThrowsAsync<PostgresException>(() => migrator.MigrateAsync(BeforeRead, Ct));
        Assert.Equal(PostgresErrorCodes.RaiseException, refusedByLease.SqlState);
        await AssertRefusedBeforeAnyDownAsync(isolated, db);
        Assert.True(await RlsForcedAsync(isolated, "FormWorkLeases"));

        // 3. Sin ajustes ni barreras Records, vuelve atrás conservando la barrera Catalogs y las respuestas existentes.
        await ExecuteInTenantAsync(
            isolated,
            tenantId,
            """DELETE FROM tenant."FormWorkLeases" WHERE "TenantId" = @tenant AND "UserId" = @user""",
            ("tenant", tenantId),
            ("user", recordLeaseUser));
        await migrator.MigrateAsync(BeforeRead, Ct);
        var appliedAfterDown = (await db.Database.GetAppliedMigrationsAsync(Ct)).ToHashSet(StringComparer.Ordinal);
        Assert.DoesNotContain(ReadMigration, appliedAfterDown);
        Assert.DoesNotContain(IndexesMigration, appliedAfterDown);
        var indexesAfterDown = await ExistingTenantIndexesAsync(isolated);
        Assert.True(indexesAfterDown.ContainsKey("IX_FormWorkLeases_TenantId_UserId"), "El Down devuelve la clave vieja de la barrera.");
        Assert.False(indexesAfterDown.ContainsKey("IX_FormWorkLeases_TenantId_UserId_Lane"));

        // 4. Al volver a migrar hacia arriba, la barrera preexistente queda en Catalogs, FormRecordCatalogFields se llena desde
        //    FormRecordValues.ChoiceFields con las posiciones del catálogo y se crean todos los índices de lectura.
        await migrator.MigrateAsync(cancellationToken: Ct);

        await using (var scope = isolated.Services.CreateAsyncScope())
        {
            using var tenantScope = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
            var verifyDb = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            var lease = await verifyDb.Set<FormWorkLease>().AsNoTracking()
                .SingleAsync(l => l.UserId == catalogLeaseUser, Ct);
            Assert.Equal(FormWorkLeaseLane.Catalogs, lease.Lane);
            Assert.Equal(FormWorkLeaseKind.Export, lease.Kind);

            var backfilled = await verifyDb.Set<FormRecordCatalogField>().AsNoTracking()
                .Where(f => f.DefinitionId == formId && f.FieldId == fieldId)
                .OrderBy(f => f.Position)
                .ToListAsync(Ct);
            Assert.Equal(2, backfilled.Count);
            Assert.Equal("dosis", backfilled[0].Key);
            Assert.Equal("Dosis", backfilled[0].Name);
            Assert.Equal(FormCatalogFieldType.Text, backfilled[0].Type);
            Assert.Equal(0, backfilled[0].Position);
            Assert.Equal("costo", backfilled[1].Key);
            Assert.Equal("Costo", backfilled[1].Name);
            Assert.Equal(FormCatalogFieldType.DecimalNumber, backfilled[1].Type);
            Assert.Equal(1, backfilled[1].Position);
        }

        foreach (var table in new[] { "FormDashboardSettings", "FormRecordCatalogFields", "FormWorkLeases" })
        {
            Assert.True(await RlsForcedAsync(isolated, table), table);
        }

        string[] expectedIndexes =
        [
            "IX_FormWorkLeases_TenantId_UserId_Lane",
            "IX_FormRecords_TenantId_DefinitionId_SubmittedAtUtc_Id",
            "IX_FormRecords_TenantId_DefinitionId_RespondentUserId",
            "IX_FormRecords_TenantId_DefinitionId_RespondentContactId",
            "IX_FormRecords_RespondentCompanyIds",
            "IX_FormRecordValues_TenantId_FieldId_ChoiceId",
            "IX_FormRecordValues_TenantId_FieldId_NumberValue",
            "IX_FormRecordValues_TenantId_FieldId_DateValue",
            "IX_FormRecordValues_Search_TextValue",
        ];
        var existingIndexes = await ExistingTenantIndexesAsync(isolated);
        foreach (var expectedIndex in expectedIndexes)
        {
            Assert.True(existingIndexes.TryGetValue(expectedIndex, out _), $"Missing index {expectedIndex}");
        }

        Assert.False(existingIndexes.ContainsKey("IX_FormWorkLeases_TenantId_UserId"));
        Assert.Contains("f_unaccent(lower(", existingIndexes["IX_FormRecordValues_Search_TextValue"], StringComparison.Ordinal);
        Assert.Contains("gin_trgm_ops", existingIndexes["IX_FormRecordValues_Search_TextValue"], StringComparison.Ordinal);
        Assert.Contains("LongText", existingIndexes["IX_FormRecordValues_Search_TextValue"], StringComparison.Ordinal);
        Assert.False(db.Database.HasPendingModelChanges());
    }

    /// <summary>
    /// La barrera nunca se queda sin la clave única de la imagen que atiende (CodeRabbit, PR #48). Un reintento de
    /// <c>FormRecordsReadIndexes</c> (un corte antes de anotarla, también con la clave del carril inválida) corre con la vieja en su
    /// lugar en cada sentencia y la arma de nuevo; el de <c>FormWorkLeasesDropUserKey</c> no toca la del carril. En la vuelta atrás,
    /// una persona que toma una barrera de cada carril después de la primera negativa encuentra la clave del carril en cada paso:
    /// armar la vieja falla, y la segunda negativa se niega con la del carril en su lugar.
    /// </summary>
    [Fact]
    public async Task Lease_barrier_keeps_a_valid_unique_key_through_index_retries_and_a_lease_taken_during_rollback()
    {
        await using var isolated = ApiFactory.ForMigrationBeforeBankEntities();
        await isolated.InitializeAsync();

        var (client, tenantId, _) = await FormsTestData.BusinessAsync(isolated, "Barrera E15");
        using var clientGuard = client;

        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(isolated.AdminConnectionString);
        options.UseOpenIddict<Guid>();
        await using var db = new ApplicationDbContext(options.Options, new NoTenant());
        var migrator = db.GetService<IMigrator>();

        // 1. Un corte de FormRecordsReadIndexes antes de anotarla, con la clave del carril a medio armar: el reintento corre con la
        //    clave vieja válida en cada sentencia y deja la del carril válida.
        await migrator.MigrateAsync(ReadMigration, Ct);
        Assert.True(await UniqueKeyValidAsync(isolated, UserKey));
        await MarkInvalidAsync(isolated, LaneKey);
        Assert.False(await UniqueKeyValidAsync(isolated, LaneKey));
        foreach (var operation in new SchemaMigrations.FormRecordsReadIndexes().UpOperations.OfType<SqlOperation>())
        {
            await ExecuteAsOwnerAsync(isolated, operation.Sql);
            Assert.True(await UniqueKeyValidAsync(isolated, UserKey), $"Sin la clave vieja después de {operation.Sql}");
        }

        Assert.True(await UniqueKeyValidAsync(isolated, LaneKey));
        await migrator.MigrateAsync(IndexesMigration, Ct);

        // 2. Un corte de FormWorkLeasesDropUserKey antes de anotarla, también después de soltar la vieja: su reintento no toca la
        //    del carril.
        for (var run = 0; run < 2; run++)
        {
            foreach (var operation in new SchemaMigrations.FormWorkLeasesDropUserKey().UpOperations.OfType<SqlOperation>())
            {
                await ExecuteAsOwnerAsync(isolated, operation.Sql);
                Assert.True(await UniqueKeyValidAsync(isolated, LaneKey), $"Sin la clave del carril después de {operation.Sql}");
            }
        }

        await migrator.MigrateAsync(cancellationToken: Ct);
        Assert.True(await UniqueKeyValidAsync(isolated, LaneKey));
        Assert.Null(await UniqueKeyValidAsync(isolated, UserKey));

        // 3. Vuelta atrás: la primera negativa pasa sin barreras, y después una persona toma una de cada carril.
        await migrator.MigrateAsync(DropUserKeyMigration, Ct);
        var person = Guid.NewGuid();
        await using var catalogs = Taken(await TakeAsync(isolated, tenantId, person, FormWorkLeaseKind.Export));
        await using var records = Taken(await TakeAsync(isolated, tenantId, person, FormWorkLeaseKind.RecordExport));

        // 4. Armar la clave vieja falla con las dos barreras de la persona; la del carril sigue y la Api la usa de árbitro.
        var duplicate = await Assert.ThrowsAsync<PostgresException>(() => migrator.MigrateAsync(BeforeRead, Ct));
        Assert.Equal(PostgresErrorCodes.UniqueViolation, duplicate.SqlState);
        Assert.Contains(DropUserKeyMigration, await db.Database.GetAppliedMigrationsAsync(Ct));
        Assert.True(await UniqueKeyValidAsync(isolated, LaneKey));
        await AssertBusyAsync(isolated, tenantId, person);

        // 5. Sin la de catálogos, la vieja se arma y los índices de lectura se van, y la segunda negativa se niega por la barrera
        //    Records con la clave del carril en su lugar.
        await catalogs.DisposeAsync();
        var refused = await Assert.ThrowsAsync<PostgresException>(() => migrator.MigrateAsync(BeforeRead, Ct));
        Assert.Equal(PostgresErrorCodes.RaiseException, refused.SqlState);
        var applied = (await db.Database.GetAppliedMigrationsAsync(Ct)).ToHashSet(StringComparer.Ordinal);
        Assert.Contains(ReadMigration, applied);
        Assert.DoesNotContain(IndexesMigration, applied);
        Assert.DoesNotContain(DropUserKeyMigration, applied);
        Assert.True(await UniqueKeyValidAsync(isolated, UserKey));
        Assert.True(await UniqueKeyValidAsync(isolated, LaneKey));
        await AssertBusyAsync(isolated, tenantId, person);

        // 6. Sin la barrera Records, la vuelta atrás termina y la clave del carril se va con la columna Lane.
        await records.DisposeAsync();
        await migrator.MigrateAsync(BeforeRead, Ct);
        Assert.Null(await UniqueKeyValidAsync(isolated, LaneKey));
        Assert.True(await UniqueKeyValidAsync(isolated, UserKey));

        await migrator.MigrateAsync(cancellationToken: Ct);
        Assert.True(await UniqueKeyValidAsync(isolated, LaneKey));
        Assert.Null(await UniqueKeyValidAsync(isolated, UserKey));
    }

    private static async Task<Result<IAsyncDisposable>> TakeAsync(ApiFactory factory, Guid tenantId, Guid userId, FormWorkLeaseKind kind)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        return await scope.ServiceProvider.GetRequiredService<IFormWorkLease>().TryTakeAsync(userId, kind, Ct);
    }

    private static IAsyncDisposable Taken(Result<IAsyncDisposable> result)
    {
        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : null);
        return result.Value;
    }

    // El INSERT … ON CONFLICT ("TenantId", "UserId", "Lane") de la Api encuentra su árbitro: responde ocupado, sin 42P10.
    private static async Task AssertBusyAsync(ApiFactory factory, Guid tenantId, Guid userId)
    {
        var again = await TakeAsync(factory, tenantId, userId, FormWorkLeaseKind.RecordExport);
        Assert.True(again.IsFailure);
        Assert.Equal(FormRecordExportErrors.BusyCode, again.Error.Code);
    }

    private static async Task ExecuteAsOwnerAsync(ApiFactory factory, string sql)
    {
        await using var connection = new NpgsqlConnection(factory.AdminConnectionString);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(Ct);
    }

    // Como un CREATE INDEX CONCURRENTLY cortado: pg_index lo marca inválido, que solo puede tocar el superusuario.
    private static async Task MarkInvalidAsync(ApiFactory factory, string index)
    {
        await using var superuser = new NpgsqlConnection(
            new NpgsqlConnectionStringBuilder(factory.BootstrapConnectionString) { Database = factory.DatabaseName }.ConnectionString);
        await superuser.OpenAsync(Ct);
        await using var command = new NpgsqlCommand(
            $"""UPDATE pg_index SET indisvalid = false WHERE indexrelid = 'tenant."{index}"'::regclass""",
            superuser);
        Assert.Equal(1, await command.ExecuteNonQueryAsync(Ct));
    }

    /// <returns>Si el índice de la barrera es único y válido, o null si no está.</returns>
    private static async Task<bool?> UniqueKeyValidAsync(ApiFactory factory, string index)
    {
        await using var connection = new NpgsqlConnection(factory.AdminConnectionString);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand("""
            SELECT entry.indisunique AND entry.indisvalid FROM pg_index entry JOIN pg_class named ON named.oid = entry.indexrelid
            WHERE entry.indrelid = 'tenant."FormWorkLeases"'::regclass AND named.relname = @index
            """, connection);
        command.Parameters.AddWithValue("index", index);
        return (bool?)await command.ExecuteScalarAsync(Ct);
    }

    private static async Task<Guid> CreateFormDefinitionAsync(HttpClient client, string name, string prefix)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, FormsTestData.Forms)
        {
            Content = JsonContent.Create(new
            {
                name,
                prefix,
                audience = "Both",
                submitLabel = "Enviar",
                questions = new object[]
                {
                    new { type = "ShortText", label = "Nota", required = true, maxLength = 80 },
                },
            }),
        };
        req.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
        using var res = await client.SendAsync(req, Ct);
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync(Ct));
        return doc.RootElement.GetProperty("id").GetGuid();
    }

    private static async Task SeedTenantRowsAsync(
        ApiFactory factory,
        Guid tenantId,
        Guid userId,
        Guid definitionId,
        string fieldKey,
        string fieldName)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenantScope = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var nowUtc = new DateTime(2026, 12, 4, 14, 0, 0, DateTimeKind.Utc);
        var settings = FormDashboardSettings.Create(
            userId,
            definitionId,
            ["received"],
            new Dictionary<string, string> { ["respondents"] = "count" },
            nowUtc).Value;
        var catalogField = FormRecordCatalogField.Create(
            definitionId,
            Guid.NewGuid(),
            Guid.NewGuid(),
            fieldKey,
            fieldName,
            FormCatalogFieldType.Text,
            0);

        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            var db = services.GetRequiredService<ApplicationDbContext>();
            db.Add(settings);
            db.Add(catalogField);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess);
    }

    private static async Task SeedDashboardSettingsOnlyAsync(
        ApiFactory factory,
        Guid tenantId,
        Guid userId,
        Guid definitionId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenantScope = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var settings = FormDashboardSettings.Create(
            userId,
            definitionId,
            ["received"],
            new Dictionary<string, string>(),
            new DateTime(2026, 12, 4, 14, 0, 0, DateTimeKind.Utc)).Value;
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            services.GetRequiredService<ApplicationDbContext>().Add(settings);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess);
    }

    private static async Task<(Guid FormId, Guid QuestionFieldId)> CaptureResponseWithCatalogFieldsAsync(
        ApiFactory factory,
        HttpClient client,
        Guid tenantId,
        Guid ownerId)
    {
        Guid catalogId;
        Guid item1Id;
        Guid item2Id;

        await using (var setupScope = factory.Services.CreateAsyncScope())
        {
            using var _ = setupScope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
            var catalogService = setupScope.ServiceProvider.GetRequiredService<IFormCatalogService>();
            var created = await catalogService.CreateAsync(
                new CreateFormCatalogRequest(
                    "Insumos backfill",
                    null,
                    FormCatalogSource.Manual,
                    FormCatalogValueType.Text,
                    [],
                    null,
                    null,
                    null,
                    [
                        new FormCatalogFieldInput(null, "f1", "dosis", "Dosis", FormCatalogFieldType.Text, null, false, false, 40, null, null),
                        new FormCatalogFieldInput(null, "f2", "costo", "Costo", FormCatalogFieldType.DecimalNumber, null, false, false, null, null, null),
                    ]),
                Ct);
            Assert.True(created.IsSuccess);
            catalogId = created.Value.Catalog.Id;
            var dosisFieldId = created.Value.Catalog.Fields.Single(f => f.Key == "dosis").Id;
            var costoFieldId = created.Value.Catalog.Fields.Single(f => f.Key == "costo").Id;

            // La primera opción deja "dosis" vacía y sella solo "costo" (posición 1 en el catálogo, ord 1 en el JSON de esa fila);
            // la segunda opción sella ambas. El backfill debe respetar la posición real en el catálogo (0 y 1).
            var updated = await catalogService.UpdateAsync(
                new UpdateFormCatalogRequest(
                    catalogId,
                    "Insumos backfill",
                    null,
                    true,
                    created.Value.Catalog.Version,
                    [
                        new FormCatalogItemInput(
                            null,
                            "i1",
                            "I-1",
                            "Atrazina",
                            null,
                            null,
                            true,
                            new Dictionary<Guid, JsonElement?>
                            {
                                [costoFieldId] = JsonSerializer.SerializeToElement("15.5"),
                            }),
                        new FormCatalogItemInput(
                            null,
                            "i2",
                            "I-2",
                            "Glifosato",
                            null,
                            null,
                            true,
                            new Dictionary<Guid, JsonElement?>
                            {
                                [dosisFieldId] = JsonSerializer.SerializeToElement("2 L/ha"),
                                [costoFieldId] = JsonSerializer.SerializeToElement("12.25"),
                            }),
                    ],
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    [
                        new FormCatalogFieldInput(dosisFieldId, null, "dosis", "Dosis", FormCatalogFieldType.Text, null, false, false, 40, null, null),
                        new FormCatalogFieldInput(costoFieldId, null, "costo", "Costo", FormCatalogFieldType.DecimalNumber, null, false, false, null, null, null),
                    ]),
                Ct);
            Assert.True(updated.IsSuccess);
            item1Id = updated.Value.ItemIdentityMap.Single(i => i.LocalId == "i1").ItemId;
            item2Id = updated.Value.ItemIdentityMap.Single(i => i.LocalId == "i2").ItemId;
        }

        Guid formId;
        using (var req = new HttpRequestMessage(HttpMethod.Post, FormsTestData.Forms)
        {
            Content = JsonContent.Create(new
            {
                name = "Aplicación backfill",
                prefix = "BKF",
                audience = "Both",
                submitLabel = "Enviar",
                questions = new object[]
                {
                    new
                    {
                        type = "MultiChoice",
                        label = "Insumos",
                        required = true,
                        minSelections = 1,
                        maxSelections = 5,
                        catalogId,
                    },
                },
            }),
        })
        {
            req.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
            using var res = await client.SendAsync(req, Ct);
            Assert.Equal(HttpStatusCode.Created, res.StatusCode);
            using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync(Ct));
            formId = doc.RootElement.GetProperty("id").GetGuid();
        }

        Guid versionId = Guid.Empty;
        await using (var sealScope = factory.Services.CreateAsyncScope())
        {
            using var _ = sealScope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
            var saved = await sealScope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            {
                var sealDb = sealScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var nowUtc = new DateTime(2026, 12, 4, 13, 0, 0, DateTimeKind.Utc);
                var definition = await sealDb.Set<FormDefinition>().SingleAsync(d => d.Id == formId, ct);
                var state = await sealDb.Set<FormDefinitionState>().SingleAsync(s => s.DefinitionId == formId, ct);
                state.LockPrefix(nowUtc);
                var version = FormVersion.Seal(definition, 1, ownerId, nowUtc).Value;
                versionId = version.Id;
                var publication = FormPublication.Create(formId, version.Id, ownerId, nowUtc);
                Assert.True(publication.BeginPreparing().IsSuccess);
                Assert.True(publication.PublishAndActivate(state, nowUtc).IsSuccess);
                sealDb.Add(version);
                sealDb.Add(publication);
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
            Assert.True(saved.IsSuccess);
        }

        var detail = await client.GetFromJsonAsync<JsonElement>($"{FormsTestData.Forms}/{formId}", Ct);
        var questionFieldId = detail.GetProperty("questions")[0].GetProperty("fieldId").GetGuid();

        await using (var captureScope = factory.Services.CreateAsyncScope())
        {
            captureScope.ServiceProvider.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenantId, TenantKind.Business);
            var sink = captureScope.ServiceProvider.GetRequiredService<IStructuredRecordSink>();
            var r1 = await sink.CaptureAsync(
                new StructuredRecordCapture(
                    $"whatsapp:{Guid.CreateVersion7():D}",
                    formId,
                    versionId,
                    StructuredRecipient.Member(ownerId),
                    new DateTime(2026, 12, 4, 13, 10, 0, DateTimeKind.Utc),
                    [
                        new StructuredCapturedValue(
                            questionFieldId,
                            Choices:
                            [
                                new StructuredChosenOption(item1Id, "Atrazina", catalogId, "I-1"),
                                new StructuredChosenOption(item2Id, "Glifosato", catalogId, "I-2"),
                            ]),
                    ],
                    "es-AR"),
                Ct);
            Assert.True(r1.IsSuccess);
        }

        return (formId, questionFieldId);
    }

    private static async Task<long> CountRowsAsTenantAsync(NpgsqlConnection connection, Guid? tenantId, string table)
    {
        await using var tx = await connection.BeginTransactionAsync(Ct);
        await using (var setScope = new NpgsqlCommand("SELECT set_config('app.tenant_id', @tenant, true)", connection, tx))
        {
            setScope.Parameters.AddWithValue("tenant", tenantId?.ToString("D") ?? string.Empty);
            await setScope.ExecuteScalarAsync(Ct);
        }

        await using var count = new NpgsqlCommand($"SELECT COUNT(*) FROM tenant.\"{table}\"", connection, tx);
        var result = (long)(await count.ExecuteScalarAsync(Ct))!;
        await tx.RollbackAsync(Ct);
        return result;
    }

    private static async Task ExecuteInTenantAsync(
        ApiFactory factory,
        Guid tenantId,
        string sql,
        params (string Name, object Value)[] parameters)
    {
        await using var connection = new NpgsqlConnection(factory.AdminConnectionString);
        await connection.OpenAsync(Ct);
        await using (var enter = new NpgsqlCommand("SELECT set_config('app.tenant_id', @tenant, false)", connection))
        {
            enter.Parameters.AddWithValue("tenant", tenantId.ToString("D"));
            await enter.ExecuteNonQueryAsync(Ct);
        }

        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var (name, value) in parameters) command.Parameters.AddWithValue(name, value);
        await command.ExecuteNonQueryAsync(Ct);
    }

    // La negativa corre antes que cualquier Down de la E15: las cuatro migraciones siguen anotadas y la barrera conserva el índice
    // del carril, el árbitro del ON CONFLICT de FormWorkLeaseStore, sin la clave vieja que frenaría un segundo carril de la misma
    // persona.
    private static async Task AssertRefusedBeforeAnyDownAsync(ApiFactory factory, ApplicationDbContext db)
    {
        var applied = (await db.Database.GetAppliedMigrationsAsync(Ct)).ToHashSet(StringComparer.Ordinal);
        Assert.Contains(ReadMigration, applied);
        Assert.Contains(IndexesMigration, applied);
        Assert.Contains(DropUserKeyMigration, applied);
        Assert.Contains(RolesMigration, applied);
        var indexes = await ExistingTenantIndexesAsync(factory);
        Assert.True(indexes.ContainsKey("IX_FormWorkLeases_TenantId_UserId_Lane"), "Una negativa no suelta el índice del carril.");
        Assert.False(indexes.ContainsKey("IX_FormWorkLeases_TenantId_UserId"), "Una negativa no devuelve la clave vieja.");
    }

    private static async Task<bool> RlsForcedAsync(ApiFactory factory, string table)
    {
        await using var connection = new NpgsqlConnection(factory.AdminConnectionString);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand(
            $"SELECT relforcerowsecurity FROM pg_class WHERE oid = 'tenant.\"{table}\"'::regclass",
            connection);
        return (bool)(await command.ExecuteScalarAsync(Ct))!;
    }

    private static async Task<Dictionary<string, string>> ExistingTenantIndexesAsync(ApiFactory factory)
    {
        await using var connection = new NpgsqlConnection(factory.AdminConnectionString);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand(
            "SELECT indexname, indexdef FROM pg_indexes WHERE schemaname = 'tenant'",
            connection);
        await using var reader = await command.ExecuteReaderAsync(Ct);
        var indexes = new Dictionary<string, string>(StringComparer.Ordinal);
        while (await reader.ReadAsync(Ct))
        {
            indexes[reader.GetString(0)] = reader.GetString(1);
        }

        return indexes;
    }

    private sealed class NoTenant : ITenantContext
    {
        public Guid? TenantId => null;
        public TenantKind? TenantKind => null;
        public Guid RequiredTenantId => throw new InvalidOperationException("No tenant.");
    }
}

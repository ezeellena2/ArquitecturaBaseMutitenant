using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

[Collection(ApiTestGroup.Name)]
public sealed class FormCatalogDeletionTests(ApiFactory factory)
{
    private const string Route = FormsTestData.Catalogs + "/{id}/deletion";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Removing_the_last_draft_reference_never_authorizes_deletion_or_exposes_the_private_form()
    {
        var (client, tenant, _) = await FormsTestData.BusinessAsync(factory, "Historial del catálogo");
        using var owner = client;
        using var manager = await FormsTestData.MemberAsync(factory, tenant, Permissions.Forms.CatalogsManage);
        var catalog = await FormsTestData.CreateManualAsync(factory, tenant, "Sedes", ("A", "Norte"), ("B", "Sur"));
        await AssertBlockedAsync(manager, catalog, 2, "HistoryIncomplete");

        var form = await CreateDraftAsync(owner, catalog.Id);
        var contract = new ContractExampleRecorder("forms-catalog-deletion.json");
        await AssertBlockedAsync(manager, catalog, 2, "Used", contract);

        var formId = form.GetProperty("id").GetGuid();
        var version = form.GetProperty("version").GetUInt32();
        using var removed = await owner.DeleteAsync($"{FormsTestData.Forms}/{formId}?version={version}", Ct);
        Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
        await AssertBlockedAsync(manager, catalog, 2, "Used");

        using var foreign = (await FormsTestData.BusinessAsync(factory, "Otra organización")).Client;
        using var missing = await foreign.GetAsync($"{FormsTestData.Catalogs}/{catalog.Id}/deletion", Ct);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        var problem = await contract.RecordAsync("Catálogo de otra organización", "GET", Route, missing, Ct);
        Assert.Equal(FormCatalogErrors.NotFoundCode, problem.GetProperty("code").GetString());
        contract.Publish();
    }

    [Fact]
    public async Task An_inactive_person_attribute_is_still_positive_evidence()
    {
        var (client, tenant, actor) = await FormsTestData.BusinessAsync(factory, "Datos reservados");
        using var owner = client;
        var catalog = await FormsTestData.CreateManualAsync(factory, tenant, "Zonas", ("A", "Norte"));
        var data = await FormsTestData.PersonDataAsync(factory, tenant, actor, service =>
            service.CreateAsync(new CreateFormPersonDataRequest("Zona privada", null, FormPersonDataType.Catalog, catalog.Id), Ct));
        await FormsTestData.PersonDataAsync(factory, tenant, actor, service =>
            service.UpdateAsync(new UpdateFormPersonDataRequest(data.Id, data.Name, data.Type, catalog.Id, false, data.Version, null), Ct));
        await AssertBlockedAsync(owner, catalog, 1, "Used");
    }

    [Fact]
    public async Task Preview_counts_inactive_options_and_returns_the_new_revision_without_enabling_delete()
    {
        var (client, tenant, _) = await FormsTestData.BusinessAsync(factory, "Opciones propias");
        using var owner = client;
        var catalog = await FormsTestData.CreateManualAsync(factory, tenant, "Sucursales", ("A", "Norte"));
        var path = $"{FormsTestData.Catalogs}/{catalog.Id}";
        using var update = await owner.PutAsJsonAsync(path, new
        {
            catalog.Name,
            catalog.Version,
            isActive = true,
            items = new[] { new { localId = "inactive", code = "B", text = "Sur", isActive = false } },
        }, Ct);
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);
        var version = (await update.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("version").GetUInt32();
        Assert.NotEqual(catalog.Version, version);
        await AssertBlockedAsync(owner, catalog with { Version = version }, 2, "HistoryIncomplete");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public async Task Replacing_a_published_version_removes_current_usage_but_never_proves_absence_of_history(int records)
    {
        var (client, tenant, actor) = await FormsTestData.BusinessAsync(factory, "Versión retirada");
        using var owner = client;
        var catalog = await FormsTestData.CreateManualAsync(factory, tenant, "Sedes", ("A", "Norte"));
        var path = $"{FormsTestData.Catalogs}/{catalog.Id}";
        var items = await owner.GetFromJsonAsync<JsonElement>(path + "/items", Ct);
        var itemId = items.GetProperty("items")[0].GetProperty("id").GetGuid();
        var form = await CreateDraftAsync(owner, catalog.Id);
        var formId = form.GetProperty("id").GetGuid();
        var now = new DateTime(2026, 12, 18, 12, 0, 0, DateTimeKind.Utc);
        await FormsTestData.PublishWithRecordsAsync(factory, tenant, formId, actor, records, now, (id, questions) =>
            [FormRecordValue.ForChoice(id, questions[0].FieldId, FormQuestionType.Choice, 0, itemId, "Norte", catalog.Id, "A")]);

        using var edit = await owner.PutAsJsonAsync($"{FormsTestData.Forms}/{formId}/draft", new
        {
            name = "Formulario reservado",
            prefix = form.GetProperty("prefix").GetString(),
            audience = "Employees",
            submitLabel = "Enviar",
            questions = new[] { new { type = "ShortText", label = "Nota", required = false } },
            titles = Array.Empty<object>(),
            version = form.GetProperty("version").GetUInt32(),
        }, Ct);
        Assert.Equal(HttpStatusCode.OK, edit.StatusCode);
        await AssertBlockedAsync(owner, catalog, 1, "Used");
        await FormsTestData.PublishWithRecordsAsync(factory, tenant, formId, actor, 0, now.AddDays(1), (_, _) => []);
        var current = await owner.GetFromJsonAsync<JsonElement>(path + "/used-by", Ct);
        Assert.Empty(current.GetProperty("items").EnumerateArray());
        await AssertBlockedAsync(owner, catalog, 1, "Used");
    }

    [Fact]
    public async Task Concurrent_draft_and_legacy_import_share_a_mark_only_after_commit()
    {
        var hold = new CommitHold(context => context.ChangeTracker.Entries<FormDefinition>().Any());
        using var host = factory.WithWebHostBuilder(hold.Install);
        var (client, tenant, _) = await FormsTestData.BusinessAsync(factory, host, "Carrera de escritores");
        using var owner = client;
        var catalog = await FormsTestData.CreateManualAsync(factory, tenant, "Destino", ("A", "Norte"));

        await using var connection = new NpgsqlConnection(factory.RuntimeConnectionString);
        await connection.OpenAsync(Ct);
        await using var scope = new NpgsqlCommand("SELECT set_config('app.tenant_id', @org, false)", connection);
        scope.Parameters.AddWithValue("org", tenant.ToString());
        await scope.ExecuteNonQueryAsync(Ct);
        const string write = """
            INSERT INTO tenant."FormAuthoringOutcomes" ("TenantId", "ProposalId", "CreatedId", "Kind", "TurnId", "Provenance")
            VALUES (@org, @proposal, @catalog, 'CatalogImport', gen_random_uuid(), '{}');
            """;
        await using var legacy = new NpgsqlCommand(write, connection);
        legacy.Parameters.AddWithValue("org", tenant);
        legacy.Parameters.AddWithValue("proposal", Guid.CreateVersion7());
        legacy.Parameters.AddWithValue("catalog", catalog.Id);
        await using var count = new NpgsqlCommand("""SELECT count(*) FROM tenant."FormCatalogUses" WHERE "CatalogId" = @catalog""", connection);
        count.Parameters.AddWithValue("catalog", catalog.Id);

        await using (var failed = await connection.BeginTransactionAsync(Ct))
        {
            await legacy.ExecuteNonQueryAsync(Ct);
            Assert.Equal(1L, await count.ExecuteScalarAsync(Ct));
            var duplicate = await Assert.ThrowsAsync<PostgresException>(() => legacy.ExecuteNonQueryAsync(Ct));
            Assert.Equal(PostgresErrorCodes.UniqueViolation, duplicate.SqlState);
            await failed.RollbackAsync(Ct);
        }
        Assert.Equal(0L, await count.ExecuteScalarAsync(Ct));

        var (draft, import) = await hold.RaceAsync(host.Services,
            async () => (await CreateDraftAsync(owner, catalog.Id)).GetProperty("id").GetGuid() != Guid.Empty,
            async () =>
            {
                Assert.Equal(0L, await count.ExecuteScalarAsync(Ct));
                return await legacy.ExecuteNonQueryAsync(Ct) == 1;
            }, Ct);
        Assert.True(await draft);
        Assert.True(await import);
        Assert.True(hold.SecondWaited);
        Assert.Equal(1L, await count.ExecuteScalarAsync(Ct));
        await AssertBlockedAsync(owner, catalog, 1, "Used");
    }

    [Fact]
    public async Task Folder_assignment_does_not_mark_catalog_used_and_preserves_continuity_triggers()
    {
        var (client, tenant, _) = await FormsTestData.BusinessAsync(factory, "Carpetas y continuidad 320");
        using var owner = client;
        var catalog = await FormsTestData.CreateManualAsync(factory, tenant, "Centros de costo", ("A", "Casa central"));

        using var createdFolder = await FormsTestData.PostIdempotentAsync(owner, FormFolderTestData.Folders, new { name = "Contabilidad", icon = "🧾" });
        Assert.Equal(HttpStatusCode.Created, createdFolder.StatusCode);
        var folderId = (await createdFolder.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetGuid();

        var rev = (await owner.GetFromJsonAsync<JsonElement>($"{FormsTestData.Catalogs}/{catalog.Id:D}/folders", Ct)).GetProperty("revision").GetString()!;
        using var assigned = await owner.PutAsJsonAsync($"{FormsTestData.Catalogs}/{catalog.Id:D}/folders",
            new { revision = rev, folderIds = new[] { folderId } }, Ct);
        Assert.Equal(HttpStatusCode.OK, assigned.StatusCode);

        await using var connection = new NpgsqlConnection(factory.RuntimeConnectionString);
        await connection.OpenAsync(Ct);
        await using var scope = new NpgsqlCommand("SELECT set_config('app.tenant_id', @org, false)", connection);
        scope.Parameters.AddWithValue("org", tenant.ToString());
        await scope.ExecuteNonQueryAsync(Ct);

        // Asignar a carpeta NO crea evidencia histórica de uso y mantiene intacta la firma de triggers de continuidad (320).
        await using var usesCount = new NpgsqlCommand("""SELECT count(*) FROM tenant."FormCatalogUses" WHERE "CatalogId" = @catalog""", connection);
        usesCount.Parameters.AddWithValue("catalog", catalog.Id);
        Assert.Equal(0L, await usesCount.ExecuteScalarAsync(Ct));

        await using var writers = new NpgsqlCommand("SELECT tenant.catalog_capture_writers()", connection);
        var writersHash = Assert.IsType<string>(await writers.ExecuteScalarAsync(Ct));
        Assert.Equal(64, writersHash.Length);

        // Un catálogo con uso real asignado a carpeta sigue bloqueando el borrado y conserva su vínculo en la carpeta.
        _ = await CreateDraftAsync(owner, catalog.Id);
        await AssertBlockedAsync(owner, catalog, 1, "Used");
        var stillAssigned = await owner.GetFromJsonAsync<JsonElement>($"{FormsTestData.Catalogs}/{catalog.Id:D}/folders", Ct);
        Assert.Equal([folderId], stillAssigned.GetProperty("folderIds").EnumerateArray().Select(id => id.GetGuid()));
    }

    private static async Task<JsonElement> CreateDraftAsync(HttpClient owner, Guid catalogId)
    {
        using var created = await FormsTestData.PostIdempotentAsync(owner, FormsTestData.Forms, new
        {
            name = "Formulario reservado",
            audience = "Employees",
            submitLabel = "Enviar",
            questions = new[] { new { type = "Choice", label = "Sede", required = true, catalogId } },
        });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        return await created.Content.ReadFromJsonAsync<JsonElement>(Ct);
    }

    private static async Task AssertBlockedAsync(HttpClient client, FormCatalogResponse catalog, int count, string reason,
        ContractExampleRecorder? contract = null)
    {
        using var response = await client.GetAsync($"{FormsTestData.Catalogs}/{catalog.Id}/deletion", Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = contract is null
            ? await response.Content.ReadFromJsonAsync<JsonElement>(Ct)
            : await contract.RecordAsync("Uso protegido de un catálogo", "GET", Route, response, Ct);
        Assert.Equal(["canDelete", "ownOptionCount", "reason", "version"], body.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        Assert.False(body.GetProperty("canDelete").GetBoolean());
        Assert.Equal(catalog.Version, body.GetProperty("version").GetUInt32());
        Assert.Equal(count, body.GetProperty("ownOptionCount").GetInt32());
        Assert.Equal(reason, body.GetProperty("reason").GetString());
    }
}

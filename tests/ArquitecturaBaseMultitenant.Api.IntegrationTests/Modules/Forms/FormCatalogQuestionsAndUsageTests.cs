using System.Data.Common;
using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Repositories;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

/// <summary>
/// Pruebas de integración de la tarea B4 (E14, §6b, §5 y §10): preguntas de catálogo y presentación propia en el borrador,
/// <c>usedByCount</c>, <c>inUse</c>, <c>usedIn</c> y <c>Forms.Catalog.FieldInUse</c> con y sin <c>forms.read</c>,
/// <c>Forms.Catalog.ItemInUse</c> con <c>uses: records</c>, listado paginado <c>used-by</c> en su segunda página y aislamiento 404, y
/// volumen con 10.000 opciones y 20 campos verificado con <c>EXPLAIN (ANALYZE, FORMAT JSON)</c>.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class FormCatalogQuestionsAndUsageTests(ApiFactory factory)
{
    private const string FormsRoot = FormsTestData.Forms;
    private const string CatalogsRoot = FormsTestData.Catalogs;
    private static readonly DateTime NowUtc = new(2026, 12, 3, 16, 0, 0, DateTimeKind.Utc);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Draft_accepts_catalog_questions_and_inactive_catalogs_reemits_published_id_and_rejects_foreign_catalog()
    {
        var (ownerClient, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Borrador con catálogos");
        using var owner = ownerClient;
        var (_, otherTenantId, _) = await FormsTestData.BusinessAsync(factory, "Otra org catálogos");

        var foreignCatalog = await FormsTestData.CreateManualAsync(factory, otherTenantId, "Catálogo secreto ajeno", ("A", "Secreto"));
        var manual = await FormsTestData.CreateManualAsync(
            factory,
            tenantId,
            "Proveedores",
            [new FormCatalogFieldInput(null, "f1", "cuit", "CUIT", FormCatalogFieldType.Text, null, false, false, null, null, null)],
            [("P1", "Acme")]);
        var cuitFieldId = manual.Fields[0].Id;

        var emptyUnusable = await FormsTestData.CreateManualAsync(factory, tenantId, "Sin opciones");
        var inactive = await FormsTestData.CreateManualAsync(factory, tenantId, "De baja", ("X", "Uno"));
        using (var deact = await owner.PutAsJsonAsync($"{CatalogsRoot}/{inactive.Id}",
            new { name = inactive.Name, isActive = false, version = inactive.Version }, Ct))
        {
            Assert.Equal(HttpStatusCode.OK, deact.StatusCode);
        }

        // 1. Catálogo inexistente o de otra organización -> 400 Forms.Draft.CatalogUnavailable sin revelar nombres ajenos.
        foreach (var unavailableId in new[] { Guid.NewGuid(), foreignCatalog.Id })
        {
            using var badCreate = await PostIdempotentAsync(owner, FormsRoot, new
            {
                name = "Intento inválido",
                audience = "Employees",
                submitLabel = "Enviar",
                questions = new object[]
                {
                    new { type = "Choice", label = "Proveedor", required = true, catalogId = unavailableId },
                },
            });
            Assert.Equal(HttpStatusCode.BadRequest, badCreate.StatusCode);
            var bodyText = await badCreate.Content.ReadAsStringAsync(Ct);
            Assert.DoesNotContain("Catálogo secreto ajeno", bodyText, StringComparison.OrdinalIgnoreCase);
            var problem = JsonDocument.Parse(bodyText).RootElement;
            Assert.Equal(FormDraftErrors.CatalogUnavailableCode, problem.GetProperty("code").GetString());
            Assert.True(problem.GetProperty("errors").TryGetProperty("questions.0.catalogId", out _));
        }

        // 2. Alta con catálogo dado de baja, catálogo no usable, presentación nula y presentación propia (incluso con campo quitado/inexistente, §6b.1).
        var removedFieldId = Guid.NewGuid();
        using var createdRes = await PostIdempotentAsync(owner, FormsRoot, new
        {
            name = "Recepción de insumos",
            audience = "Employees",
            submitLabel = "Confirmar",
            questions = new object[]
            {
                new
                {
                    type = "Choice",
                    label = "Proveedor principal",
                    required = true,
                    catalogId = manual.Id,
                    presentation = new
                    {
                        title = new[] { "text", "field:" + cuitFieldId.ToString("D") },
                        description = new[] { "field:" + removedFieldId.ToString("D") },
                    },
                },
                new
                {
                    type = "MultiChoice",
                    label = "Rubros dados de baja",
                    required = false,
                    minSelections = 0,
                    maxSelections = 3,
                    catalogId = inactive.Id,
                },
                new
                {
                    type = "Choice",
                    label = "Vacío no usable",
                    required = false,
                    catalogId = emptyUnusable.Id,
                },
            },
        });
        Assert.Equal(HttpStatusCode.Created, createdRes.StatusCode);
        var created = await createdRes.Content.ReadFromJsonAsync<JsonElement>(Ct);
        var formId = created.GetProperty("id").GetGuid();
        var version = created.GetProperty("version").GetUInt32();
        var q0FieldId = created.GetProperty("questions")[0].GetProperty("fieldId").GetGuid();

        // 3. «value» en un catálogo de tipo Text -> 400 Forms.Draft.QuestionInvalid.
        using (var invalidValuePlace = await owner.PutAsJsonAsync($"{FormsRoot}/{formId}/draft", new
        {
            name = "Recepción de insumos",
            prefix = created.GetProperty("prefix").GetString(),
            audience = "Employees",
            submitLabel = "Confirmar",
            questions = new object[]
            {
                new
                {
                    fieldId = q0FieldId,
                    type = "Choice",
                    label = "Proveedor principal",
                    required = true,
                    catalogId = manual.Id,
                    presentation = new { title = new[] { "value" }, description = Array.Empty<string>() },
                },
            },
            titles = Array.Empty<object>(),
            version,
        }, Ct))
        {
            Assert.Equal(HttpStatusCode.BadRequest, invalidValuePlace.StatusCode);
            var problem = await invalidValuePlace.Content.ReadFromJsonAsync<JsonElement>(Ct);
            Assert.Equal(FormDraftErrors.QuestionInvalidCode, problem.GetProperty("code").GetString());
        }

        // 4. Sellar versión publicada con q0FieldId y agregar luego una pregunta no publicada: cambiar catalogId en q0 publicada
        // emite nuevo FieldId (T17), mientras que cambiar catalogId en la pregunta no publicada conserva su FieldId.
        var otherManual = await FormsTestData.CreateManualAsync(factory, tenantId, "Otros proveedores", ("P2", "Beta"));
        await SealPublishedVersionAsync(tenantId, ownerId, formId, activate: false);

        using var withUnpublishedRes = await owner.PutAsJsonAsync($"{FormsRoot}/{formId}/draft", new
        {
            name = "Recepción de insumos",
            prefix = created.GetProperty("prefix").GetString(),
            audience = "Employees",
            submitLabel = "Confirmar",
            questions = new object[]
            {
                new { fieldId = q0FieldId, type = "Choice", label = "Proveedor principal", required = true, catalogId = manual.Id },
                new
                {
                    type = "MultiChoice",
                    label = "Rubros nuevos sin publicar",
                    required = false,
                    minSelections = 0,
                    maxSelections = 3,
                    catalogId = manual.Id,
                },
            },
            titles = Array.Empty<object>(),
            version,
        }, Ct);
        Assert.Equal(HttpStatusCode.OK, withUnpublishedRes.StatusCode);
        var withUnpublished = await withUnpublishedRes.Content.ReadFromJsonAsync<JsonElement>(Ct);
        var unpublishedQFieldId = withUnpublished.GetProperty("questions")[1].GetProperty("fieldId").GetGuid();
        version = withUnpublished.GetProperty("version").GetUInt32();

        using var updatedRes = await owner.PutAsJsonAsync($"{FormsRoot}/{formId}/draft", new
        {
            name = "Recepción de insumos",
            prefix = created.GetProperty("prefix").GetString(),
            audience = "Employees",
            submitLabel = "Confirmar",
            questions = new object[]
            {
                new { fieldId = q0FieldId, type = "Choice", label = "Proveedor principal", required = true, catalogId = otherManual.Id },
                new
                {
                    fieldId = unpublishedQFieldId,
                    type = "MultiChoice",
                    label = "Rubros cambiados",
                    required = false,
                    minSelections = 0,
                    maxSelections = 3,
                    catalogId = otherManual.Id,
                },
            },
            titles = Array.Empty<object>(),
            version,
        }, Ct);
        Assert.Equal(HttpStatusCode.OK, updatedRes.StatusCode);
        var updated = await updatedRes.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.NotEqual(q0FieldId, updated.GetProperty("questions")[0].GetProperty("fieldId").GetGuid());
        Assert.Equal(unpublishedQFieldId, updated.GetProperty("questions")[1].GetProperty("fieldId").GetGuid());
    }

    [Fact]
    public async Task Field_in_use_and_catalog_usage_respect_forms_read_permission_across_detail_list_and_update()
    {
        var capture = new SqlReadCapture();
        using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddDbContext<ApplicationDbContext>(options => options.AddInterceptors(capture))));
        var (ownerClient, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, host, "Permisos FieldInUse");
        using var owner = ownerClient;
        using var catalogManagerOnly = await FormsTestData.MemberAsync(factory, tenantId, Permissions.Forms.CatalogsManage);

        var catalog = await FormsTestData.CreateManualAsync(
            factory,
            tenantId,
            "Proveedores críticos",
            [
                new FormCatalogFieldInput(null, "f1", "cuit", "CUIT", FormCatalogFieldType.Text, null, false, false, null, null, null),
                new FormCatalogFieldInput(null, "f2", "zona", "Zona", FormCatalogFieldType.Text, null, false, false, null, null, null),
                new FormCatalogFieldInput(null, "f3", "libre", "Libre", FormCatalogFieldType.Text, null, false, false, null, null, null),
            ],
            [("P1", "Acme")]);
        await FormsTestData.CreateManualAsync(factory, tenantId, "Catálogo sin uso", ("S1", "Uno"));

        var cuitId = catalog.Fields[0].Id;
        var zonaId = catalog.Fields[1].Id;
        var libreId = catalog.Fields[2].Id;

        // Formulario 1: usa «cuit» en el borrador.
        using var f1Res = await PostIdempotentAsync(owner, FormsRoot, new
        {
            name = "Alta de compra",
            audience = "Employees",
            submitLabel = "Enviar",
            questions = new object[]
            {
                new
                {
                    type = "Choice",
                    label = "Proveedor compra",
                    required = true,
                    catalogId = catalog.Id,
                    presentation = new { title = new[] { "text" }, description = new[] { "field:" + cuitId.ToString("D") } },
                },
            },
        });
        var f1 = await f1Res.Content.ReadFromJsonAsync<JsonElement>(Ct);
        var f1Id = f1.GetProperty("id").GetGuid();
        var f1QuestionId = f1.GetProperty("questions")[0].GetProperty("fieldId").GetGuid();

        // Formulario 2: usa «zona» en la versión activa, aunque después el borrador quitó la pregunta.
        using var f2Res = await PostIdempotentAsync(owner, FormsRoot, new
        {
            name = "Control de entrega",
            audience = "Both",
            submitLabel = "Enviar",
            questions = new object[]
            {
                new
                {
                    type = "Choice",
                    label = "Proveedor entrega",
                    required = true,
                    catalogId = catalog.Id,
                    presentation = new { title = new[] { "text", "field:" + zonaId.ToString("D") }, description = Array.Empty<string>() },
                },
            },
        });
        var f2 = await f2Res.Content.ReadFromJsonAsync<JsonElement>(Ct);
        var f2Id = f2.GetProperty("id").GetGuid();
        var f2QuestionId = f2.GetProperty("questions")[0].GetProperty("fieldId").GetGuid();
        await SealPublishedVersionAsync(tenantId, ownerId, f2Id, activate: true);

        using (var clearDraft = await owner.PutAsJsonAsync($"{FormsRoot}/{f2Id}/draft", new
        {
            name = "Control de entrega",
            prefix = f2.GetProperty("prefix").GetString(),
            audience = "Both",
            submitLabel = "Enviar",
            questions = new object[] { new { type = "ShortText", label = "Nota", required = false } },
            titles = Array.Empty<object>(),
            version = f2.GetProperty("version").GetUInt32(),
        }, Ct))
        {
            Assert.Equal(HttpStatusCode.OK, clearDraft.StatusCode);
        }

        // Las dos rutas consultan el índice y los contadores incluso cuando necesitan ordenar o detallar el uso.
        capture.Clear();
        _ = await owner.GetFromJsonAsync<JsonElement>($"{CatalogsRoot}?sort=status", Ct);
        _ = await owner.GetFromJsonAsync<JsonElement>($"{CatalogsRoot}/{catalog.Id}", Ct);
        var catalogQueries = capture.Reads().Where(read => read.Sql.Contains("FormCatalog", StringComparison.Ordinal)).ToArray();
        Assert.NotEmpty(catalogQueries);
        Assert.DoesNotContain(catalogQueries, read => read.Sql.Contains("jsonb_array_elements", StringComparison.OrdinalIgnoreCase)
            || read.Sql.Contains("jsonb_each_text", StringComparison.OrdinalIgnoreCase) || read.Sql.Contains("~*", StringComparison.Ordinal));

        // Con forms.read (Dueño): ve usedByCount=2, ordena por -usedByCount y ve usedIn con Draft y Active.
        var ownerList = await owner.GetFromJsonAsync<JsonElement>($"{CatalogsRoot}?sort=-usedByCount", Ct);
        Assert.Equal(catalog.Id, ownerList.GetProperty("items")[0].GetProperty("id").GetGuid());
        Assert.Equal(2, ownerList.GetProperty("items")[0].GetProperty("usedByCount").GetInt32());
        Assert.Equal(0, ownerList.GetProperty("items")[1].GetProperty("usedByCount").GetInt32());

        var ownerDetail = await owner.GetFromJsonAsync<JsonElement>($"{CatalogsRoot}/{catalog.Id}", Ct);
        Assert.Equal(2, ownerDetail.GetProperty("usedByCount").GetInt32());
        var ownerFields = ownerDetail.GetProperty("fields");
        Assert.True(ownerFields[0].GetProperty("inUse").GetBoolean());
        var cuitUsage = Assert.Single(ownerFields[0].GetProperty("usedIn").EnumerateArray());
        Assert.Equal((f1Id, "Alta de compra", f1QuestionId, "Proveedor compra", "Draft"),
            (cuitUsage.GetProperty("formId").GetGuid(), cuitUsage.GetProperty("formName").GetString(),
                cuitUsage.GetProperty("fieldId").GetGuid(), cuitUsage.GetProperty("questionLabel").GetString(),
                cuitUsage.GetProperty("version").GetString()));

        Assert.True(ownerFields[1].GetProperty("inUse").GetBoolean());
        var zonaUsage = Assert.Single(ownerFields[1].GetProperty("usedIn").EnumerateArray());
        Assert.Equal((f2Id, "Control de entrega", f2QuestionId, "Proveedor entrega", "Active"),
            (zonaUsage.GetProperty("formId").GetGuid(), zonaUsage.GetProperty("formName").GetString(),
                zonaUsage.GetProperty("fieldId").GetGuid(), zonaUsage.GetProperty("questionLabel").GetString(),
                zonaUsage.GetProperty("version").GetString()));

        Assert.False(ownerFields[2].GetProperty("inUse").GetBoolean());
        Assert.Empty(ownerFields[2].GetProperty("usedIn").EnumerateArray());

        // Sin forms.read (solo formcatalogs.manage): usedByCount=null, sort=-usedByCount no filtra uso (ordena por nombre), inUse=true pero usedIn=null.
        var managerList = await catalogManagerOnly.GetFromJsonAsync<JsonElement>($"{CatalogsRoot}?sort=-usedByCount", Ct);
        Assert.All(managerList.GetProperty("items").EnumerateArray(),
            item => Assert.Equal(JsonValueKind.Null, item.GetProperty("usedByCount").ValueKind));
        Assert.Equal("Catálogo sin uso", managerList.GetProperty("items")[0].GetProperty("name").GetString());

        var managerDetail = await catalogManagerOnly.GetFromJsonAsync<JsonElement>($"{CatalogsRoot}/{catalog.Id}", Ct);
        Assert.Equal(JsonValueKind.Null, managerDetail.GetProperty("usedByCount").ValueKind);
        Assert.True(managerDetail.GetProperty("fields")[0].GetProperty("inUse").GetBoolean());
        Assert.Equal(JsonValueKind.Null, managerDetail.GetProperty("fields")[0].GetProperty("usedIn").ValueKind);

        // Quitar «cuit» con forms.read -> 409 Forms.Catalog.FieldInUse con uses=["presentation"] y forms poblado.
        object RemoveCuitBody(uint ver) => new
        {
            name = catalog.Name,
            isActive = true,
            version = ver,
            fields = new object[]
            {
                new { id = zonaId, key = "zona", name = "Zona", type = "Text", required = false, unique = false },
                new { id = libreId, key = "libre", name = "Libre", type = "Text", required = false, unique = false },
            },
        };

        using (var ownerRemove = await owner.PutAsJsonAsync($"{CatalogsRoot}/{catalog.Id}", RemoveCuitBody(catalog.Version), Ct))
        {
            Assert.Equal(HttpStatusCode.Conflict, ownerRemove.StatusCode);
            var problem = await ownerRemove.Content.ReadFromJsonAsync<JsonElement>(Ct);
            Assert.Equal(FormCatalogErrors.FieldInUseCode, problem.GetProperty("code").GetString());
            Assert.Equal(["presentation"], problem.GetProperty("uses").EnumerateArray().Select(item => item.GetString()!));
            Assert.Single(problem.GetProperty("forms").EnumerateArray());
            Assert.True(problem.GetProperty("errors").TryGetProperty("fields.0", out _));
        }

        // Quitar «cuit» SIN forms.read -> 409 Forms.Catalog.FieldInUse con uses=["presentation"] y forms=null (nunca revela nombres de formularios).
        using (var managerRemove = await catalogManagerOnly.PutAsJsonAsync($"{CatalogsRoot}/{catalog.Id}", RemoveCuitBody(catalog.Version), Ct))
        {
            Assert.Equal(HttpStatusCode.Conflict, managerRemove.StatusCode);
            var raw = await managerRemove.Content.ReadAsStringAsync(Ct);
            Assert.DoesNotContain("Alta de compra", raw, StringComparison.OrdinalIgnoreCase);
            var problem = JsonDocument.Parse(raw).RootElement;
            Assert.Equal(FormCatalogErrors.FieldInUseCode, problem.GetProperty("code").GetString());
            Assert.Equal(["presentation"], problem.GetProperty("uses").EnumerateArray().Select(item => item.GetString()!));
            Assert.Equal(JsonValueKind.Null, problem.GetProperty("forms").ValueKind);
        }
    }

    [Fact]
    public async Task Item_chosen_by_a_record_cannot_be_deleted_and_reports_uses_records_but_can_be_deactivated()
    {
        var (ownerClient, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "ItemInUse records");
        using var owner = ownerClient;

        var catalog = await FormsTestData.CreateManualAsync(factory, tenantId, "Zonas", ("N", "Norte"), ("S", "Sur"), ("O", "Oeste"));
        var items = (await owner.GetFromJsonAsync<JsonElement>($"{CatalogsRoot}/{catalog.Id}/items", Ct)).GetProperty("items");
        var northId = items[0].GetProperty("id").GetGuid();
        var southId = items[1].GetProperty("id").GetGuid();
        var westId = items[2].GetProperty("id").GetGuid();

        // «Oeste» también es valor de un campo de otro catálogo (para comprobar uses: ["options", "records"]).
        var consumers = await FormsTestData.CreateManualAsync(
            factory,
            tenantId,
            "Sucursales",
            [new FormCatalogFieldInput(null, "z", "zona", "Zona", FormCatalogFieldType.Catalog, catalog.Id, false, false, null, null, null)],
            [("S1", "Central")]);
        var consumerItemId = (await owner.GetFromJsonAsync<JsonElement>($"{CatalogsRoot}/{consumers.Id}/items", Ct))
            .GetProperty("items")[0].GetProperty("id").GetGuid();
        using (var setRef = await owner.PutAsJsonAsync($"{CatalogsRoot}/{consumers.Id}", new
        {
            name = consumers.Name,
            isActive = true,
            version = consumers.Version,
            items = new[]
            {
                new
                {
                    itemId = consumerItemId,
                    code = "S1",
                    text = "Central",
                    isActive = true,
                    fields = new Dictionary<string, object?> { [consumers.Fields[0].Id.ToString("D")] = westId.ToString("D") },
                },
            },
        }, Ct))
        {
            Assert.Equal(HttpStatusCode.OK, setRef.StatusCode);
        }

        // Sembrar un formulario con una respuesta que eligió «Norte» y «Oeste».
        await SeedRecordWithCatalogChoicesAsync(tenantId, ownerId, catalog.Id, (northId, "N", "Norte"), (westId, "O", "Oeste"));

        // 1. Borrar «Norte» -> 409 Forms.Catalog.ItemInUse con uses: ["records"].
        using (var deleteNorth = await owner.PutAsJsonAsync($"{CatalogsRoot}/{catalog.Id}", new
        {
            name = catalog.Name,
            isActive = true,
            version = catalog.Version,
            deleteItems = new[] { northId },
        }, Ct))
        {
            Assert.Equal(HttpStatusCode.Conflict, deleteNorth.StatusCode);
            var problem = await deleteNorth.Content.ReadFromJsonAsync<JsonElement>(Ct);
            Assert.Equal(FormCatalogErrors.ItemInUseCode, problem.GetProperty("code").GetString());
            Assert.Equal(["records"], problem.GetProperty("uses").EnumerateArray().Select(u => u.GetString()!));
            Assert.True(problem.GetProperty("errors").TryGetProperty("deleteItems.0", out _));
        }

        // 2. Borrar «Oeste» -> 409 con uses: ["options", "records"].
        using (var deleteWest = await owner.PutAsJsonAsync($"{CatalogsRoot}/{catalog.Id}", new
        {
            name = catalog.Name,
            isActive = true,
            version = catalog.Version,
            deleteItems = new[] { westId },
        }, Ct))
        {
            Assert.Equal(HttpStatusCode.Conflict, deleteWest.StatusCode);
            var problem = await deleteWest.Content.ReadFromJsonAsync<JsonElement>(Ct);
            Assert.Equal(["options", "records"], problem.GetProperty("uses").EnumerateArray().Select(u => u.GetString()!));
        }

        // 3. Dar de baja «Norte» y borrar «Sur» (que nadie eligió) -> 200 OK.
        using var validUpdate = await owner.PutAsJsonAsync($"{CatalogsRoot}/{catalog.Id}", new
        {
            name = catalog.Name,
            isActive = true,
            version = catalog.Version,
            items = new[] { new { itemId = northId, code = "N", text = "Norte", isActive = false } },
            deleteItems = new[] { southId },
        }, Ct);
        Assert.Equal(HttpStatusCode.OK, validUpdate.StatusCode);
    }

    /// <summary>
    /// B11 de la E16 (129): una opción que nombra un filtro fijo del borrador o de la versión activa de un formulario suma
    /// <c>uses: forms</c>, y una que tiene una persona en sus datos, también en un dato dado de baja que conserva sus valores,
    /// <c>uses: people</c>, al final y en ese orden. No se borra ninguna del pedido, y todas se pueden dar de baja.
    /// </summary>
    [Fact]
    public async Task Item_named_by_a_fixed_filter_or_held_by_a_person_cannot_be_deleted_and_reports_forms_and_people_but_can_be_deactivated()
    {
        var (ownerClient, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "ItemInUse forms people");
        using var owner = ownerClient;
        var zones = await FormsTestData.CreateManualAsync(factory, tenantId, "Zonas", ("N", "Norte"), ("S", "Sur"), ("E", "Este"), ("O", "Oeste"));
        var items = (await owner.GetFromJsonAsync<JsonElement>($"{CatalogsRoot}/{zones.Id}/items", Ct)).GetProperty("items");
        var (northId, southId, eastId, westId) = (items[0].GetProperty("id").GetGuid(), items[1].GetProperty("id").GetGuid(),
            items[2].GetProperty("id").GetGuid(), items[3].GetProperty("id").GetGuid());
        var clients = await FormsTestData.CreateManualAsync(factory, tenantId, "Clientes",
            [new FormCatalogFieldInput(null, "f1", "zona", "Zona", FormCatalogFieldType.Catalog, zones.Id, false, false, null, null, null,
                FormCatalogFieldRole.Filter)],
            [("C1", "Acme")]);

        // La versión activa filtra con «Norte»; después, el borrador pasa a filtrar con «Sur».
        using (var created = await PostIdempotentAsync(owner, FormsRoot, new
        {
            name = "Visitas",
            audience = "Employees",
            submitLabel = "Enviar",
            questions = new object[]
            {
                new
                {
                    type = "Choice", label = "Cliente", required = true, catalogId = clients.Id,
                    recipientFilters = new[] { new { fieldId = clients.Fields[0].Id, mode = "fixed", value = northId.ToString("D") } },
                },
            },
        }))
        {
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            var formId = (await created.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetGuid();
            await SealPublishedVersionAsync(tenantId, ownerId, formId, activate: true);
            await RuntimeExecuteAsync(tenantId, """
                UPDATE tenant."FormDefinitions"
                SET "Draft" = jsonb_set("Draft", '{questions,0,recipientFilters,0,value}', to_jsonb(@value::text))
                WHERE "Id" = @form
                """, ("value", southId.ToString("D")), ("form", formId));
        }

        // Ana tiene «Sur» en «Zona»; Beto, «Este» en «Zona anterior», un dato dado de baja que conserva sus valores.
        var zone = await CatalogPersonDataAsync(tenantId, ownerId, "Zona", zones.Id);
        var formerZone = await CatalogPersonDataAsync(tenantId, ownerId, "Zona anterior", zones.Id);
        await RuntimeExecuteAsync(tenantId, """UPDATE tenant."FormPersonDataDefinitions" SET "IsActive" = false WHERE "Id" = @id""",
            ("id", formerZone.Id));
        await SetPersonValueAsync(tenantId, await OrganizationJourney.AddNamedMemberAsync(factory, tenantId, "Ana", Ct), zone.Id, southId);
        await SetPersonValueAsync(tenantId, await OrganizationJourney.AddNamedMemberAsync(factory, tenantId, "Beto", Ct), formerZone.Id, eastId);

        async Task AssertInUseAsync(Guid[] deleteItems, string field, string[] uses)
        {
            using var rejected = await owner.PutAsJsonAsync($"{CatalogsRoot}/{zones.Id}", new
            {
                name = zones.Name,
                isActive = true,
                version = zones.Version,
                deleteItems,
            }, Ct);
            Assert.Equal(HttpStatusCode.Conflict, rejected.StatusCode);
            var problem = await rejected.Content.ReadFromJsonAsync<JsonElement>(Ct);
            Assert.Equal(FormCatalogErrors.ItemInUseCode, problem.GetProperty("code").GetString());
            Assert.Equal(uses, problem.GetProperty("uses").EnumerateArray().Select(use => use.GetString()!));
            Assert.True(problem.GetProperty("errors").TryGetProperty(field, out _), field);
        }

        // «Oeste» no la usa nadie, pero el pedido no borra ninguna: el error nombra la primera en uso, en su posición.
        await AssertInUseAsync([westId, northId], "deleteItems.1", [FormCatalogErrors.UsedByForms]);
        await AssertInUseAsync([southId], "deleteItems.0", [FormCatalogErrors.UsedByForms, FormCatalogErrors.UsedByPeople]);
        await AssertInUseAsync([eastId], "deleteItems.0", [FormCatalogErrors.UsedByPeople]);

        // Las tres se dan de baja y «Oeste» se borra.
        using var saved = await owner.PutAsJsonAsync($"{CatalogsRoot}/{zones.Id}", new
        {
            name = zones.Name,
            isActive = true,
            version = zones.Version,
            items = new[]
            {
                new { itemId = northId, code = "N", text = "Norte", isActive = false },
                new { itemId = southId, code = "S", text = "Sur", isActive = false },
                new { itemId = eastId, code = "E", text = "Este", isActive = false },
            },
            deleteItems = new[] { westId },
        }, Ct);
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        var left = (await owner.GetFromJsonAsync<JsonElement>($"{CatalogsRoot}/{zones.Id}/items", Ct)).GetProperty("items");
        Assert.Equal([(northId, false), (southId, false), (eastId, false)], left.EnumerateArray()
            .Select(item => (item.GetProperty("id").GetGuid(), item.GetProperty("isActive").GetBoolean())));
    }

    /// <summary>
    /// B11 de la E16, con dos actores: guardar un filtro fijo espera el bloqueo de la fuente de su campo, como quien borra una de sus
    /// opciones; si la borró mientras tanto, el guardado no queda nombrando una opción que ya no está.
    /// </summary>
    [Fact]
    public async Task Saving_a_fixed_filter_waits_for_the_source_lock_and_rejects_the_option_deleted_meanwhile()
    {
        var (ownerClient, tenantId, _) = await FormsTestData.BusinessAsync(factory, "Filtro fijo y borrado");
        using var owner = ownerClient;
        var zones = await FormsTestData.CreateManualAsync(factory, tenantId, "Zonas", ("N", "Norte"), ("S", "Sur"));
        var southId = (await owner.GetFromJsonAsync<JsonElement>($"{CatalogsRoot}/{zones.Id}/items", Ct))
            .GetProperty("items")[1].GetProperty("id").GetGuid();
        var clients = await FormsTestData.CreateManualAsync(factory, tenantId, "Clientes",
            [new FormCatalogFieldInput(null, "f1", "zona", "Zona", FormCatalogFieldType.Catalog, zones.Id, false, false, null, null, null,
                FormCatalogFieldRole.Filter)],
            [("C1", "Acme")]);

        var key = FormCatalogRepository.LockKey(tenantId, zones.Id);
        var (connection, transaction) = await FormsTestData.HoldLockAsync(factory, key);
        Task<HttpResponseMessage> saving;
        await using (connection)
        await using (transaction)
        {
            saving = PostIdempotentAsync(owner, FormsRoot, new
            {
                name = "Visitas",
                audience = "Employees",
                submitLabel = "Enviar",
                questions = new object[]
                {
                    new
                    {
                        type = "Choice", label = "Cliente", required = true, catalogId = clients.Id,
                        recipientFilters = new[] { new { fieldId = clients.Fields[0].Id, mode = "fixed", value = southId.ToString("D") } },
                    },
                },
            });
            await FormsTestData.WaitForLockWaitersAsync(factory, key, 1);
            Assert.False(saving.IsCompleted, "El guardado espera a quien borra la opción.");
            await using (var delete = new NpgsqlCommand("""
                SELECT set_config('app.tenant_id', @tenant, true);
                DELETE FROM tenant."FormCatalogItems" WHERE "Id" = @id;
                """, connection, transaction))
            {
                delete.Parameters.AddWithValue("tenant", tenantId.ToString());
                delete.Parameters.AddWithValue("id", southId);
                await delete.ExecuteNonQueryAsync(Ct);
            }

            await transaction.CommitAsync(Ct);
        }

        using var saved = await saving;
        Assert.Equal(HttpStatusCode.BadRequest, saved.StatusCode);
        var problem = await saved.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal(FormDraftErrors.RecipientFilterInvalidCode, problem.GetProperty("code").GetString());
        Assert.True(problem.GetProperty("errors").TryGetProperty("questions.0.recipientFilters.0", out _));
    }

    /// <summary>
    /// E16, precisión 6, con dos actores: guardar un filtro según quien lo recibe espera el bloqueo de su dato, el mismo que toma quien
    /// le cambia la fuente o lo da de baja, antes que el de los catálogos. Si lo dio de baja mientras tanto, el borrador no queda
    /// filtrando por un dato que ya no sirve: el que llega segundo ve el cambio.
    /// </summary>
    [Fact]
    public async Task Saving_a_recipient_filter_waits_for_the_data_lock_and_rejects_the_data_deactivated_meanwhile()
    {
        var (ownerClient, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Filtro según quien lo recibe");
        using var owner = ownerClient;
        var zones = await FormsTestData.CreateManualAsync(factory, tenantId, "Zonas", ("N", "Norte"), ("S", "Sur"));
        var clients = await FormsTestData.CreateManualAsync(factory, tenantId, "Clientes",
            [new FormCatalogFieldInput(null, "f1", "zona", "Zona", FormCatalogFieldType.Catalog, zones.Id, false, false, null, null, null,
                FormCatalogFieldRole.Filter)],
            [("C1", "Acme")]);
        var zone = await CatalogPersonDataAsync(tenantId, ownerId, "Zona", zones.Id);

        var key = FormPersonDataRepository.DataLockKey(tenantId, zone.Id);
        var (connection, transaction) = await FormsTestData.HoldLockAsync(factory, key);
        Task<HttpResponseMessage> saving;
        await using (connection)
        await using (transaction)
        {
            saving = PostIdempotentAsync(owner, FormsRoot, new
            {
                name = "Visitas",
                audience = "Employees",
                submitLabel = "Enviar",
                questions = new object[]
                {
                    new
                    {
                        type = "Choice", label = "Cliente", required = true, catalogId = clients.Id,
                        recipientFilters = new[] { new { fieldId = clients.Fields[0].Id, mode = "recipient", personDataId = zone.Id } },
                    },
                },
            });
            await FormsTestData.WaitForLockWaitersAsync(factory, key, 1);
            Assert.False(saving.IsCompleted, "El guardado espera a quien cambia el dato del filtro.");
            await using (var deactivate = new NpgsqlCommand("""
                SELECT set_config('app.tenant_id', @tenant, true);
                UPDATE tenant."FormPersonDataDefinitions" SET "IsActive" = false WHERE "Id" = @id;
                """, connection, transaction))
            {
                deactivate.Parameters.AddWithValue("tenant", tenantId.ToString());
                deactivate.Parameters.AddWithValue("id", zone.Id);
                await deactivate.ExecuteNonQueryAsync(Ct);
            }

            await transaction.CommitAsync(Ct);
        }

        using var saved = await saving;
        Assert.Equal(HttpStatusCode.BadRequest, saved.StatusCode);
        var problem = await saved.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal(FormDraftErrors.RecipientFilterInvalidCode, problem.GetProperty("code").GetString());
        Assert.True(problem.GetProperty("errors").TryGetProperty("questions.0.recipientFilters.0", out _));
    }

    [Fact]
    public async Task Used_by_endpoint_paginates_into_second_page_searches_sorts_and_returns_404_for_foreign_catalog()
    {
        var (ownerClient, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "UsedBy paginado");
        using var owner = ownerClient;
        var (_, otherTenantId, _) = await FormsTestData.BusinessAsync(factory, "UsedBy otra org");

        var catalog = await FormsTestData.CreateManualAsync(factory, tenantId, "Equipos", ("E1", "Tractor"));
        var foreignCatalog = await FormsTestData.CreateManualAsync(factory, otherTenantId, "Ajeno", ("A1", "Uno"));

        // 11 formularios que lo usan en su borrador + 1 que lo usa solo en su versión activa = 12 formularios, más 1 que no lo usa.
        for (var i = 1; i <= 11; i++)
        {
            using var res = await PostIdempotentAsync(owner, FormsRoot, new
            {
                name = $"Formulario {i:D2}",
                audience = "Employees",
                submitLabel = "Enviar",
                questions = new object[] { new { type = "Choice", label = "Equipo", required = true, catalogId = catalog.Id } },
            });
            Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        }

        using (var activeOnlyRes = await PostIdempotentAsync(owner, FormsRoot, new
        {
            name = "Formulario 12 Ágil",
            audience = "Employees",
            submitLabel = "Enviar",
            questions = new object[] { new { type = "Choice", label = "Equipo", required = true, catalogId = catalog.Id } },
        }))
        {
            var created = await activeOnlyRes.Content.ReadFromJsonAsync<JsonElement>(Ct);
            var f12Id = created.GetProperty("id").GetGuid();
            await SealPublishedVersionAsync(tenantId, ownerId, f12Id, activate: true);
            using var removeFromDraft = await owner.PutAsJsonAsync($"{FormsRoot}/{f12Id}/draft", new
            {
                name = "Formulario 12 Ágil",
                prefix = created.GetProperty("prefix").GetString(),
                audience = "Employees",
                submitLabel = "Enviar",
                questions = Array.Empty<object>(),
                titles = Array.Empty<object>(),
                version = created.GetProperty("version").GetUInt32(),
            }, Ct);
            Assert.Equal(HttpStatusCode.OK, removeFromDraft.StatusCode);
        }

        using (var unrelated = await PostIdempotentAsync(owner, FormsRoot,
            new { name = "Sin catálogo", audience = "Employees", submitLabel = "Enviar" }))
        {
            Assert.Equal(HttpStatusCode.Created, unrelated.StatusCode);
        }

        // Página 1 y segunda página.
        var page1 = await owner.GetFromJsonAsync<JsonElement>($"{CatalogsRoot}/{catalog.Id}/used-by?page=1&pageSize=10&sort=name", Ct);
        Assert.Equal(12, page1.GetProperty("totalCount").GetInt32());
        Assert.Equal(10, page1.GetProperty("items").GetArrayLength());
        Assert.Equal("Formulario 01", page1.GetProperty("items")[0].GetProperty("name").GetString());

        var page2 = await owner.GetFromJsonAsync<JsonElement>($"{CatalogsRoot}/{catalog.Id}/used-by?page=2&pageSize=10&sort=name", Ct);
        Assert.Equal(12, page2.GetProperty("totalCount").GetInt32());
        Assert.Equal(2, page2.GetProperty("items").GetArrayLength());
        Assert.Equal(["Formulario 11", "Formulario 12 Ágil"],
            page2.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("name").GetString()!));

        // Orden descendente y búsqueda sin acentos.
        var desc = await owner.GetFromJsonAsync<JsonElement>($"{CatalogsRoot}/{catalog.Id}/used-by?sort=-name", Ct);
        Assert.Equal("Formulario 12 Ágil", desc.GetProperty("items")[0].GetProperty("name").GetString());

        var searched = await owner.GetFromJsonAsync<JsonElement>($"{CatalogsRoot}/{catalog.Id}/used-by?search=agil", Ct);
        Assert.Equal(1, searched.GetProperty("totalCount").GetInt32());

        // Permisos, validación y aislamiento 404.
        using var anonymous = FormsTestData.Client(factory);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync($"{CatalogsRoot}/{catalog.Id}/used-by", Ct)).StatusCode);

        using var onlyCatalogsRead = await FormsTestData.MemberAsync(factory, tenantId, Permissions.Forms.CatalogsRead);
        Assert.Equal(HttpStatusCode.Forbidden, (await onlyCatalogsRead.GetAsync($"{CatalogsRoot}/{catalog.Id}/used-by", Ct)).StatusCode);

        Assert.Equal(HttpStatusCode.BadRequest, (await owner.GetAsync($"{CatalogsRoot}/{catalog.Id}/used-by?sort=status", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await owner.GetAsync($"{CatalogsRoot}/{Guid.NewGuid()}/used-by", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await owner.GetAsync($"{CatalogsRoot}/{foreignCatalog.Id}/used-by", Ct)).StatusCode);
    }

    [Fact]
    public async Task Volume_ten_thousand_options_and_twenty_fields_use_indexes_without_seq_scan_in_offer_and_record_checks()
    {
        var capture = new SqlReadCapture();
        using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddDbContext<ApplicationDbContext>(options => options.AddInterceptors(capture))));
        var (ownerClient, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, host, "Volumen B4 10k");
        using var owner = ownerClient;

        const int totalOptions = FormCatalogLimits.MaxItems;
        const int totalFields = FormCatalogLimits.MaxFields;

        var catalog = await FormsTestData.CreateManualAsync(
            factory,
            tenantId,
            "Insumos 10k",
            [.. Enumerable.Range(1, totalFields).Select(f => new FormCatalogFieldInput(
                null, $"f{f}", $"campo_{f:D2}", $"Campo {f:D2}", FormCatalogFieldType.Text, null, false, false, null, null, null))],
            [.. Enumerable.Range(1, totalOptions).Select(i => ($"C{i:D5}", $"Opción {i:D5}"))]);

        var field1Id = catalog.Fields[0].Id;
        var field2Id = catalog.Fields[1].Id;
        using (var presRes = await owner.PutAsJsonAsync($"{CatalogsRoot}/{catalog.Id}", new
        {
            name = catalog.Name,
            isActive = true,
            version = catalog.Version,
            presentation = new
            {
                title = new[] { "text" },
                description = new[] { "field:" + field1Id.ToString("D"), "field:" + field2Id.ToString("D") },
            },
        }, Ct))
        {
            Assert.Equal(HttpStatusCode.OK, presRes.StatusCode);
        }

        var firstItems = (await owner.GetFromJsonAsync<JsonElement>($"{CatalogsRoot}/{catalog.Id}/items?pageSize=10", Ct)).GetProperty("items");
        var chosenItemId = firstItems[0].GetProperty("id").GetGuid();
        var deletableItemId = firstItems[1].GetProperty("id").GetGuid();
        await SeedRecordWithCatalogChoicesAsync(tenantId, ownerId, catalog.Id, (chosenItemId, "C00001", "Opción 00001"));
        await AnalyzeTablesAsync();

        // 1. FormOfferBuilder sobre catálogo de 10.000 opciones y 20 campos: lee 201 y 21 con índice, sin Seq Scan ni FieldValuesJson entero.
        capture.Clear();
        await using (var scope = host.Services.CreateAsyncScope())
        {
            using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
            var offerBuilder = scope.ServiceProvider.GetRequiredService<FormOfferBuilder>();
            var choiceQ = Guid.NewGuid();
            var multiQ = Guid.NewGuid();
            var version = new StructuredFormVersion(
                Guid.NewGuid(),
                Guid.NewGuid(),
                1,
                "VOL",
                "Volumen",
                StructuredFormAudience.Employees,
                "Enviar",
                [
                    new StructuredFormQuestion(choiceQ, StructuredQuestionType.Choice, "Elegir una", null, true, null, null, null, null, catalog.Id, null, []),
                    new StructuredFormQuestion(multiQ, StructuredQuestionType.MultiChoice, "Elegir varias", null, true, null, null, 1, 5, catalog.Id, null, []),
                ],
                [],
                new string('b', 64));

            var offer = await offerBuilder.BuildAsync(version, StructuredRecipient.Member(ownerId), "es-AR", Ct);
            Assert.Equal(2, offer.Problems.Count);
            Assert.All(offer.Problems, p => Assert.Equal(FormOfferErrors.TooManyOptionsCode, p.Code));
        }

        await AssertIndexedAndBoundedAsync(tenantId, capture.Reads(), maxRows: 201, "armar oferta 10k");

        // 2. Comprobar ItemInUse (uses: records) al intentar borrar chosenItemId en catálogo de 10k opciones: índice sobre FormRecordValues sin Seq Scan.
        var currentVersion = (await owner.GetFromJsonAsync<JsonElement>($"{CatalogsRoot}/{catalog.Id}", Ct)).GetProperty("version").GetUInt32();
        capture.Clear();
        using (var deleteUsed = await owner.PutAsJsonAsync($"{CatalogsRoot}/{catalog.Id}", new
        {
            name = catalog.Name,
            isActive = true,
            version = currentVersion,
            deleteItems = new[] { chosenItemId, deletableItemId },
        }, Ct))
        {
            Assert.Equal(HttpStatusCode.Conflict, deleteUsed.StatusCode);
            var problem = await deleteUsed.Content.ReadFromJsonAsync<JsonElement>(Ct);
            Assert.Equal(FormCatalogErrors.ItemInUseCode, problem.GetProperty("code").GetString());
            Assert.Equal(["records"], problem.GetProperty("uses").EnumerateArray().Select(u => u.GetString()!));
        }

        var recordReads = capture.Reads().Where(r => r.Sql.Contains("FormRecordValues", StringComparison.Ordinal)).ToList();
        Assert.NotEmpty(recordReads);
        await AssertIndexedAndBoundedAsync(tenantId, recordReads, maxRows: 10, "comprobar FormRecordValues con índice");
    }

    /// <summary>
    /// E17 · B5: un formulario borrado sale de <c>usedByCount</c> (la lista, el detalle y su orden, que da la advertencia al dar de baja
    /// el catálogo) y de «Lo usan»; uno dado de baja sigue contando.
    /// </summary>
    [Fact]
    public async Task A_deleted_form_leaves_the_usage_count_and_used_by_while_a_deactivated_one_still_counts()
    {
        var usage = await DeletedAndDeactivatedUsersAsync("Uso borrado");
        using var owner = usage.Owner;

        var list = await owner.GetFromJsonAsync<JsonElement>($"{CatalogsRoot}?sort=-usedByCount", Ct);
        Assert.Equal((usage.Clients.Id, 1), (list.GetProperty("items")[0].GetProperty("id").GetGuid(),
            list.GetProperty("items")[0].GetProperty("usedByCount").GetInt32()));
        var detail = await owner.GetFromJsonAsync<JsonElement>($"{CatalogsRoot}/{usage.Clients.Id}", Ct);
        Assert.Equal(1, detail.GetProperty("usedByCount").GetInt32());
        var usedBy = await owner.GetFromJsonAsync<JsonElement>($"{CatalogsRoot}/{usage.Clients.Id}/used-by", Ct);
        Assert.Equal([usage.DeactivatedId], usedBy.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("formId").GetGuid()));
    }

    /// <summary>
    /// E17 · B5: un formulario borrado sale de <c>usedIn</c> (por la presentación y por un filtro) y no frena quitar un campo
    /// (<c>Forms.Catalog.FieldInUse</c>); uno dado de baja sí.
    /// </summary>
    [Fact]
    public async Task A_deleted_form_leaves_used_in_and_does_not_hold_a_field_while_a_deactivated_one_does()
    {
        var usage = await DeletedAndDeactivatedUsersAsync("Campo borrado");
        using var owner = usage.Owner;
        var (cuitId, zoneId, noteId) = (usage.Clients.Fields[0].Id, usage.Clients.Fields[1].Id, usage.Clients.Fields[2].Id);

        var fields = (await owner.GetFromJsonAsync<JsonElement>($"{CatalogsRoot}/{usage.Clients.Id}", Ct)).GetProperty("fields");
        IEnumerable<Guid> FormsOf(int index) => fields[index].GetProperty("usedIn").EnumerateArray()
            .Select(used => used.GetProperty("formId").GetGuid()).Distinct();
        Assert.False(fields[0].GetProperty("inUse").GetBoolean());
        Assert.Empty(FormsOf(0));
        Assert.Equal([usage.DeactivatedId], FormsOf(1));
        Assert.Equal([usage.DeactivatedId], FormsOf(2));

        object Cuit() => new { id = cuitId, key = "cuit", name = "CUIT", type = "Text", required = false, unique = false };
        object Zone() => new
        {
            id = zoneId,
            key = "zona",
            name = "Zona",
            type = "Catalog",
            sourceCatalogId = usage.Zones.Id,
            role = "Filter",
            required = false,
            unique = false,
        };
        object Note() => new { id = noteId, key = "nota", name = "Nota", type = "Text", required = false, unique = false };
        object Body(params object[] kept) => new { name = usage.Clients.Name, isActive = true, version = usage.Clients.Version, fields = kept };

        using (var held = await owner.PutAsJsonAsync($"{CatalogsRoot}/{usage.Clients.Id}", Body(Cuit(), Zone()), Ct))
        {
            Assert.Equal(HttpStatusCode.Conflict, held.StatusCode);
            var problem = await held.Content.ReadFromJsonAsync<JsonElement>(Ct);
            Assert.Equal(FormCatalogErrors.FieldInUseCode, problem.GetProperty("code").GetString());
            Assert.All(problem.GetProperty("forms").EnumerateArray(),
                used => Assert.Equal(usage.DeactivatedId, used.GetProperty("formId").GetGuid()));
        }

        using var removed = await owner.PutAsJsonAsync($"{CatalogsRoot}/{usage.Clients.Id}", Body(Zone(), Note()), Ct);
        Assert.True(removed.StatusCode == HttpStatusCode.OK, await removed.Content.ReadAsStringAsync(Ct));
    }

    /// <summary>
    /// E17 · B5: la opción que nombra el filtro fijo de un formulario borrado se borra; la de uno dado de baja sigue en uso
    /// (<c>Forms.Catalog.ItemInUse</c> con <c>uses: forms</c>).
    /// </summary>
    [Fact]
    public async Task A_deleted_form_does_not_hold_a_catalog_option_while_a_deactivated_one_does()
    {
        var usage = await DeletedAndDeactivatedUsersAsync("Opción borrada");
        using var owner = usage.Owner;

        using (var held = await owner.PutAsJsonAsync($"{CatalogsRoot}/{usage.Zones.Id}", new
        {
            name = usage.Zones.Name,
            isActive = true,
            version = usage.Zones.Version,
            deleteItems = new[] { usage.NorthId },
        }, Ct))
        {
            Assert.Equal(HttpStatusCode.Conflict, held.StatusCode);
            var problem = await held.Content.ReadFromJsonAsync<JsonElement>(Ct);
            Assert.Equal(FormCatalogErrors.ItemInUseCode, problem.GetProperty("code").GetString());
            Assert.Equal([FormCatalogErrors.UsedByForms], problem.GetProperty("uses").EnumerateArray().Select(use => use.GetString()!));
        }

        using var removed = await owner.PutAsJsonAsync($"{CatalogsRoot}/{usage.Zones.Id}", new
        {
            name = usage.Zones.Name,
            isActive = true,
            version = usage.Zones.Version,
            deleteItems = new[] { usage.SouthId },
        }, Ct);
        Assert.True(removed.StatusCode == HttpStatusCode.OK, await removed.Content.ReadAsStringAsync(Ct));
    }

    private sealed record DeletedUsage(HttpClient Owner, FormCatalogResponse Zones, FormCatalogResponse Clients, Guid NorthId,
        Guid SouthId, Guid DeactivatedId);

    // Dos formularios publicados que usan «Clientes» en el borrador y en la versión activa, con su presentación y un filtro fijo de
    // «Zonas»: «De baja» con «Nota» y «Norte», dado de baja por su ruta, y «Borrado» con «CUIT» y «Sur», borrado por la suya.
    private async Task<DeletedUsage> DeletedAndDeactivatedUsersAsync(string name)
    {
        var (owner, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, name);
        var zones = await FormsTestData.CreateManualAsync(factory, tenantId, "Zonas", ("N", "Norte"), ("S", "Sur"));
        var items = (await owner.GetFromJsonAsync<JsonElement>($"{CatalogsRoot}/{zones.Id}/items", Ct)).GetProperty("items");
        var (northId, southId) = (items[0].GetProperty("id").GetGuid(), items[1].GetProperty("id").GetGuid());
        var clients = await FormsTestData.CreateManualAsync(factory, tenantId, "Clientes",
            [
                new FormCatalogFieldInput(null, "f1", "cuit", "CUIT", FormCatalogFieldType.Text, null, false, false, null, null, null),
                new FormCatalogFieldInput(null, "f2", "zona", "Zona", FormCatalogFieldType.Catalog, zones.Id, false, false, null, null, null,
                    FormCatalogFieldRole.Filter),
                new FormCatalogFieldInput(null, "f3", "nota", "Nota", FormCatalogFieldType.Text, null, false, false, null, null, null),
            ],
            [("C1", "Acme")]);

        async Task<Guid> PublishedAsync(string formName, Guid presentationFieldId, Guid zoneItemId)
        {
            using var created = await PostIdempotentAsync(owner, FormsRoot, new
            {
                name = formName,
                audience = "Employees",
                submitLabel = "Enviar",
                questions = new object[]
                {
                    new
                    {
                        type = "Choice", label = "Cliente", required = true, catalogId = clients.Id,
                        presentation = new { title = new[] { "text" }, description = new[] { "field:" + presentationFieldId.ToString("D") } },
                        recipientFilters = new[] { new { fieldId = clients.Fields[1].Id, mode = "fixed", value = zoneItemId.ToString("D") } },
                    },
                },
            });
            Assert.True(created.StatusCode == HttpStatusCode.Created, await created.Content.ReadAsStringAsync(Ct));
            var formId = (await created.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetGuid();
            await SealPublishedVersionAsync(tenantId, ownerId, formId, activate: true);
            return formId;
        }

        var deactivated = await PublishedAsync("De baja", clients.Fields[2].Id, northId);
        var deleted = await PublishedAsync("Borrado", clients.Fields[0].Id, southId);
        using (var deactivation = await owner.PostAsync($"{FormsRoot}/{deactivated}/deactivation", content: null, Ct))
        {
            Assert.Equal(HttpStatusCode.OK, deactivation.StatusCode);
        }

        var version = (await owner.GetFromJsonAsync<JsonElement>($"{FormsRoot}/{deleted}", Ct)).GetProperty("version").GetUInt32();
        using (var deletion = await owner.DeleteAsync($"{FormsRoot}/{deleted}?version={version}", Ct))
        {
            Assert.True(deletion.StatusCode == HttpStatusCode.NoContent, await deletion.Content.ReadAsStringAsync(Ct));
        }

        return new DeletedUsage(owner, zones, clients, northId, southId, deactivated);
    }

    private async Task AnalyzeTablesAsync()
    {
        await using var connection = new NpgsqlConnection(factory.AdminConnectionString);
        await connection.OpenAsync(Ct);
        await using var cmd = new NpgsqlCommand(
            """ANALYZE tenant."FormCatalogItems"; ANALYZE tenant."FormRecordValues"; ANALYZE tenant."FormDefinitions";""",
            connection);
        await cmd.ExecuteNonQueryAsync(Ct);
    }

    private async Task AssertIndexedAndBoundedAsync(Guid tenantId, IReadOnlyList<CapturedSql> reads, int maxRows, string step)
    {
        Assert.NotEmpty(reads);
        await using var connection = new NpgsqlConnection(factory.AdminConnectionString);
        await connection.OpenAsync(Ct);
        await using (var setup = new NpgsqlCommand("SET enable_seqscan = off; SELECT set_config('app.tenant_id', @tenant, false)", connection))
        {
            setup.Parameters.AddWithValue("tenant", tenantId.ToString("D"));
            await setup.ExecuteNonQueryAsync(Ct);
        }

        foreach (var read in reads)
        {
            await using var explain = new NpgsqlCommand("EXPLAIN (ANALYZE, FORMAT JSON) " + read.Sql, connection);
            foreach (var (name, value) in read.Parameters) explain.Parameters.AddWithValue(name, value);
            using var doc = JsonDocument.Parse((string)(await explain.ExecuteScalarAsync(Ct))!);
            var root = doc.RootElement[0].GetProperty("Plan");
            Assert.False(HasSeqScanOnLargeTable(root), $"{step}: hizo Seq Scan sobre tabla masiva\n{read.Sql}\n{root}");
            if (read.Sql.Contains("FormCatalogItems", StringComparison.Ordinal) || read.Sql.Contains("FormRecordValues", StringComparison.Ordinal))
            {
                Assert.True(root.GetProperty("Actual Rows").GetDouble() <= maxRows,
                    $"{step}: trajo más de {maxRows} filas\n{read.Sql}");
            }
        }
    }

    private static bool HasSeqScanOnLargeTable(JsonElement node) =>
        (node.GetProperty("Node Type").GetString() == "Seq Scan"
            && node.TryGetProperty("Relation Name", out var rel)
            && rel.GetString() is "FormCatalogItems" or "FormRecordValues")
        || (node.TryGetProperty("Plans", out var children) && children.EnumerateArray().Any(HasSeqScanOnLargeTable));

    private async Task SealPublishedVersionAsync(Guid tenantId, Guid userId, Guid formId, bool activate)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var actor = services.GetRequiredService<IExecutionActorScope>().Enter(
            new Application.Models.Request.ExecutionActor(userId, Domain.Users.Access.Business, tenantId, "es-AR", "America/Argentina/Buenos_Aires")
            { TenantKind = TenantKind.Business });

        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async token =>
        {
            var db = services.GetRequiredService<ApplicationDbContext>();
            var definition = await db.Set<FormDefinition>().SingleAsync(row => row.TenantId == tenantId && row.Id == formId, token);
            var state = await db.Set<FormDefinitionState>().SingleAsync(row => row.TenantId == tenantId && row.DefinitionId == formId, token);
            var versionNumber = (await db.Set<FormVersion>().Where(v => v.TenantId == tenantId && v.DefinitionId == formId)
                .MaxAsync(v => (int?)v.Number, token) ?? 0) + 1;
            var sealedVersion = FormVersion.Seal(definition, versionNumber, userId, NowUtc).Value;
            state.LockPrefix(NowUtc);
            db.Add(sealedVersion);
            if (activate)
            {
                var pub = FormPublication.Create(formId, sealedVersion.Id, userId, NowUtc);
                Assert.True(pub.BeginPreparing().IsSuccess);
                Assert.True(pub.PublishAndActivate(state, NowUtc).IsSuccess);
                db.Add(pub);
            }
            db.Entry(state).State = EntityState.Modified;
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess, saved.IsFailure ? saved.Error.Code : null);
    }

    private async Task SeedRecordWithCatalogChoicesAsync(Guid tenantId, Guid userId, Guid catalogId,
        params (Guid ItemId, string Code, string Label)[] chosen)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var actor = services.GetRequiredService<IExecutionActorScope>().Enter(
            new Application.Models.Request.ExecutionActor(userId, Domain.Users.Access.Business, tenantId, "es-AR", "America/Argentina/Buenos_Aires")
            { TenantKind = TenantKind.Business });

        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            var db = services.GetRequiredService<ApplicationDbContext>();
            var definition = FormDefinition.Create(
                "Respuesta sembrada",
                "R" + Guid.NewGuid().ToString("N")[..5].ToUpperInvariant(),
                FormAudience.Employees,
                "Enviar",
                [new FormDraftQuestionInput(null, FormQuestionType.MultiChoice, "Zonas", null, true, null, null, 1, 5, catalogId, null, [])],
                []).Value;
            var state = FormDefinitionState.Create(definition.Id);
            state.LockPrefix(NowUtc);
            var version = FormVersion.Seal(definition, 1, userId, NowUtc).Value;
            var pub = FormPublication.Create(definition.Id, version.Id, userId, NowUtc);
            pub.BeginPreparing();
            pub.PublishAndActivate(state, NowUtc);
            var number = state.IssueNextNumber();
            var record = FormRecord.CreateMember(definition.Id, version.Id, number, $"whatsapp:{Guid.CreateVersion7():N}",
                "whatsapp", userId, [], NowUtc, NowUtc);
            var questionFieldId = version.ReadQuestions()[0].FieldId;

            db.Add(definition);
            db.Add(version);
            db.Add(state);
            db.Add(pub);
            db.Add(record);
            for (short pos = 0; pos < chosen.Length; pos++)
            {
                db.Add(FormRecordValue.ForChoice(record.Id, questionFieldId, FormQuestionType.MultiChoice, pos,
                    chosen[pos].ItemId, chosen[pos].Label, catalogId, chosen[pos].Code, null, null, null));
            }

            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess, saved.IsFailure ? saved.Error.Code : null);
    }

    /// <summary>Un dato de las personas que elige de <paramref name="catalogId"/>, creado por el servicio como la dueña.</summary>
    private async Task<FormPersonDataRow> CatalogPersonDataAsync(Guid tenantId, Guid ownerId, string name, Guid catalogId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var accessor = services.GetRequiredService<IHttpContextAccessor>();
        accessor.HttpContext = new DefaultHttpContext
        {
            RequestServices = services,
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", ownerId.ToString("D"))], "test")),
        };
        try
        {
            using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId, TenantKind.Business);
            var created = await services.GetRequiredService<IFormPersonDataService>().CreateAsync(
                new CreateFormPersonDataRequest(name, null, FormPersonDataType.Catalog, catalogId), Ct);
            Assert.True(created.IsSuccess, created.IsFailure ? created.Error.Code : null);
            return created.Value;
        }
        finally
        {
            accessor.HttpContext = null;
        }
    }

    /// <summary>La opción guardada en un dato de una persona, como la escribe <see cref="FormPersonDataValues"/>.</summary>
    private Task SetPersonValueAsync(Guid tenantId, Guid memberId, Guid personDataId, Guid optionId) =>
        RuntimeExecuteAsync(tenantId, """
            INSERT INTO tenant."FormPersonDataValues" ("Id", "TenantId", "CreatedAtUtc", "MemberId", "Values")
            VALUES (gen_random_uuid(), @tenant, now(), @member, @values::jsonb)
            """, ("tenant", tenantId), ("member", memberId),
            ("values", JsonSerializer.Serialize(new Dictionary<string, string> { [personDataId.ToString("D")] = optionId.ToString("D") })));

    private async Task RuntimeExecuteAsync(Guid tenantId, string sql, params (string Name, object Value)[] parameters)
    {
        await using var connection = await RuntimeRoleConnection.OpenAsync(factory.RuntimeConnectionString, tenantId, Ct);
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var (name, value) in parameters) command.Parameters.AddWithValue(name, value);
        Assert.True(await command.ExecuteNonQueryAsync(Ct) > 0, "La prueba no escribió nada.");
    }

    private static async Task<HttpResponseMessage> PostIdempotentAsync(HttpClient client, string url, object body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
        return await client.SendAsync(request, Ct);
    }

    private sealed record CapturedSql(string Sql, (string Name, object Value)[] Parameters);

    private sealed class SqlReadCapture : DbCommandInterceptor
    {
        private readonly List<CapturedSql> _reads = [];

        public void Clear()
        {
            lock (_reads) _reads.Clear();
        }

        public IReadOnlyList<CapturedSql> Reads()
        {
            lock (_reads) return [.. _reads];
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData,
            InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            Capture(command);
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }

        private void Capture(DbCommand command)
        {
            var sql = command.CommandText;
            if (!sql.TrimStart().StartsWith("SELECT", StringComparison.Ordinal)
                || sql.TrimEnd().TrimEnd(';').Contains(';', StringComparison.Ordinal))
            {
                return;
            }

            (string, object)[] parameters =
            [
                .. command.Parameters.Cast<DbParameter>()
                    .Select(p => (p.ParameterName, p.Value ?? DBNull.Value)),
            ];
            lock (_reads) _reads.Add(new CapturedSql(sql, parameters));
        }
    }
}

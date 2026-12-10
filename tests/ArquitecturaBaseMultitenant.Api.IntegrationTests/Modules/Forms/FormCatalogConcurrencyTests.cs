using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

/// <summary>
/// El bloqueo del catálogo (C4): dos personas que suben y bajan opciones del mismo catálogo a la vez esperan las dos su lock; la
/// primera guarda y la segunda, con la versión vieja, recibe el 409 común, sin cruzar posiciones ni chocar con la restricción
/// diferida (un 500). Desde la E13, guardar bloquea también las fuentes de los campos, en la misma llamada y el mismo orden.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class FormCatalogConcurrencyTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Two_people_moving_options_at_once_wait_for_the_catalog_lock_and_the_late_one_gets_409()
    {
        var (first, tenantId, _) = await FormsTestData.BusinessAsync(factory, "Subir y bajar");
        using var owner = first;
        using var second = await FormsTestData.MemberAsync(factory, tenantId, Permissions.Forms.CatalogsManage);
        var catalog = await FormsTestData.CreateManualAsync(factory, tenantId, "Orden", ("A", "Uno"), ("B", "Dos"), ("C", "Tres"));
        var path = $"{FormsTestData.Catalogs}/{catalog.Id:D}";
        var middle = (await OptionsAsync(owner, path)).Single(option => option.Code == "B").Id;

        var key = AdvisoryLockKeys.For(tenantId, "forms-catalog", catalog.Id);
        var (connection, transaction) = await FormsTestData.HoldLockAsync(factory, key);
        Task<HttpResponseMessage> up, down;
        await using (connection)
        await using (transaction)
        {
            up = owner.PutAsJsonAsync(path, Save(catalog.Version, middle, "Up"), Ct);
            down = second.PutAsJsonAsync(path, Save(catalog.Version, middle, "Down"), Ct);
            await FormsTestData.WaitForLockWaitersAsync(factory, key, 2);
            Assert.False(up.IsCompleted || down.IsCompleted, "Ninguno guarda mientras otro tiene el catálogo.");
            await transaction.CommitAsync(Ct);
        }

        using var upResponse = await up;
        using var downResponse = await down;
        var statuses = new[] { upResponse.StatusCode, downResponse.StatusCode };
        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Conflict], statuses.Order());
        var late = upResponse.StatusCode == HttpStatusCode.Conflict ? upResponse : downResponse;
        using (var problem = JsonDocument.Parse(await late.Content.ReadAsStringAsync(Ct)))
            Assert.Equal("General.ConcurrencyConflict", problem.RootElement.GetProperty("code").GetString());

        // Solo el movimiento que guardó: B sube a la primera o baja a la última, y las posiciones siguen seguidas.
        string[] expected = upResponse.StatusCode == HttpStatusCode.OK ? ["B", "A", "C"] : ["A", "C", "B"];
        Assert.Equal(expected, (await OptionsAsync(owner, path)).Select(option => option.Code));
    }

    /// <summary>
    /// Un catálogo y su fuente (E13): guardar un valor de «De un catálogo» espera el bloqueo de la fuente, así lee sus opciones
    /// después de que otra persona las cambia (acá, dar de baja la opción elegida, que deja de servir como valor nuevo). Dos
    /// catálogos que son fuente uno del otro, guardados a la vez, toman los dos bloqueos en el mismo orden: los dos guardan, sin
    /// esperarse en cruz.
    /// </summary>
    [Fact]
    public async Task Saving_a_value_waits_for_its_source_and_two_catalogs_that_source_each_other_never_deadlock()
    {
        var (first, tenantId, _) = await FormsTestData.BusinessAsync(factory, "Catálogo y fuente");
        using var owner = first;
        using var second = await FormsTestData.MemberAsync(factory, tenantId, Permissions.Forms.CatalogsManage);
        var zones = await FormsTestData.CreateManualAsync(factory, tenantId, "Zonas", ("N", "Norte"), ("S", "Sur"));
        var zonesPath = $"{FormsTestData.Catalogs}/{zones.Id:D}";
        var zoneOptions = await OptionsAsync(owner, zonesPath);
        var catalog = Value(await RunAsync(tenantId, service => service.CreateAsync(new CreateFormCatalogRequest("Proveedores", null,
            FormCatalogSource.Manual, null, [new FormCatalogItemInput(null, "p", "P1", "Uno", null, null, true)], null, null, null,
            [new FormCatalogFieldInput(null, "zona", null, "Zona", FormCatalogFieldType.Catalog, zones.Id, false, false, null, null, null)]),
            Ct))).Catalog;
        var path = $"{FormsTestData.Catalogs}/{catalog.Id:D}";
        var option = (await OptionsAsync(owner, path))[0].Id;
        var zona = catalog.Fields[0].Id;
        var zonesKey = AdvisoryLockKeys.For(tenantId, "forms-catalog", zones.Id);

        // Otra persona tiene la fuente y da de baja Norte: el guardado espera y, al leer, Norte ya no sirve.
        var (connection, transaction) = await FormsTestData.HoldLockAsync(factory, zonesKey);
        Task<HttpResponseMessage> waiting;
        await using (connection)
        await using (transaction)
        {
            waiting = owner.PutAsJsonAsync(path, SaveValue("Proveedores", catalog.Version, option, "P1", "Uno", zona, zoneOptions[0].Id), Ct);
            await FormsTestData.WaitForLockWaitersAsync(factory, zonesKey, 1);
            Assert.False(waiting.IsCompleted, "El guardado espera el bloqueo de su fuente.");
            await using (var deactivate = new NpgsqlCommand("""
                SELECT set_config('app.tenant_id', @tenant, true);
                UPDATE tenant."FormCatalogItems" SET "IsActive" = false WHERE "Id" = @id;
                """, connection, transaction))
            {
                deactivate.Parameters.AddWithValue("tenant", tenantId.ToString());
                deactivate.Parameters.AddWithValue("id", zoneOptions[0].Id);
                await deactivate.ExecuteNonQueryAsync(Ct);
            }

            await transaction.CommitAsync(Ct);
        }

        using (var rejected = await waiting)
        {
            var body = await rejected.Content.ReadAsStringAsync(Ct);
            Assert.True(rejected.StatusCode == HttpStatusCode.BadRequest, body);
            using var problem = JsonDocument.Parse(body);
            Assert.Equal("Forms.Catalog.FieldValueInvalid", problem.RootElement.GetProperty("code").GetString());
        }

        // Zonas suma un campo que toma sus valores de Proveedores: cada uno es fuente del otro.
        var currentZones = Value(await RunAsync(tenantId, service => service.GetAsync(zones.Id, Ct)));
        var zonesVersion = Value(await RunAsync(tenantId, service => service.UpdateAsync(new UpdateFormCatalogRequest(zones.Id, "Zonas",
            null, true, currentZones.Version, null, null, null, null, null, null, null,
            [new FormCatalogFieldInput(null, "proveedor", null, "Proveedor", FormCatalogFieldType.Catalog, catalog.Id, false, false, null,
                null, null)]), Ct))).Version;
        var proveedor = Value(await RunAsync(tenantId, service => service.GetAsync(zones.Id, Ct))).Fields[0].Id;
        var catalogKey = AdvisoryLockKeys.For(tenantId, "forms-catalog", catalog.Id);
        string[] keys = [.. new[] { catalogKey, zonesKey }.Order(StringComparer.Ordinal)];

        (connection, transaction) = await FormsTestData.HoldLockAsync(factory, keys[0]);
        Task<HttpResponseMessage> saveCatalog, saveZones;
        await using (connection)
        await using (transaction)
        {
            await using (var lockSecond = new NpgsqlCommand("SELECT pg_advisory_xact_lock(hashtextextended(@key, 0))", connection, transaction))
            {
                lockSecond.Parameters.AddWithValue("key", keys[1]);
                await lockSecond.ExecuteNonQueryAsync(Ct);
            }

            saveCatalog = owner.PutAsJsonAsync(path, SaveValue("Proveedores", catalog.Version, option, "P1", "Uno", zona, zoneOptions[1].Id), Ct);
            saveZones = second.PutAsJsonAsync(zonesPath,
                SaveValue("Zonas", zonesVersion, zoneOptions[1].Id, zoneOptions[1].Code, "Sur", proveedor, option), Ct);
            await FormsTestData.WaitForLockWaitersAsync(factory, keys[0], 2);
            Assert.False(saveCatalog.IsCompleted || saveZones.IsCompleted, "Ninguno guarda mientras otro tiene los dos catálogos.");
            await transaction.CommitAsync(Ct);
        }

        using var catalogResponse = await saveCatalog;
        using var zonesResponse = await saveZones;
        Assert.True(catalogResponse.StatusCode == HttpStatusCode.OK, await catalogResponse.Content.ReadAsStringAsync(Ct));
        Assert.True(zonesResponse.StatusCode == HttpStatusCode.OK, await zonesResponse.Content.ReadAsStringAsync(Ct));
    }

    /// <summary>
    /// Lo que protege la E13 (B6), con dos personas a la vez: una guarda «Norte» como valor de un campo de Proveedores mientras otra
    /// borra «Norte» de Zonas, y una le suma a Clientes un campo que toma sus valores de Rubros mientras otra da de baja Rubros. Cada
    /// par toma el bloqueo de la fuente: la segunda espera a la primera y, al leer, encuentra lo que guardó, así queda el error
    /// (<c>ItemInUse</c> con <c>uses: options</c>, y <c>SourceInUse</c>) y no un valor ni un campo que apunten a algo que ya no está.
    /// </summary>
    [Fact]
    public async Task Removing_what_another_person_is_saving_waits_for_the_source_lock_and_ends_with_the_error()
    {
        var (first, tenantId, _) = await FormsTestData.BusinessAsync(factory, "Exclusiones a la vez");
        using var owner = first;
        using var second = await FormsTestData.MemberAsync(factory, tenantId, Permissions.Forms.CatalogsManage);
        var zones = await FormsTestData.CreateManualAsync(factory, tenantId, "Zonas", ("N", "Norte"), ("S", "Sur"));
        var zonesPath = $"{FormsTestData.Catalogs}/{zones.Id:D}";
        var north = (await OptionsAsync(owner, zonesPath))[0].Id;
        var catalog = Value(await RunAsync(tenantId, service => service.CreateAsync(new CreateFormCatalogRequest("Proveedores", null,
            FormCatalogSource.Manual, null, [new FormCatalogItemInput(null, "p", "P1", "Uno", null, null, true)], null, null, null,
            [new FormCatalogFieldInput(null, "zona", null, "Zona", FormCatalogFieldType.Catalog, zones.Id, false, false, null, null, null)]),
            Ct))).Catalog;
        var path = $"{FormsTestData.Catalogs}/{catalog.Id:D}";
        var option = (await OptionsAsync(owner, path))[0].Id;
        var zonesKey = AdvisoryLockKeys.For(tenantId, "forms-catalog", zones.Id);

        // Primero llega el guardado de Norte y detrás el borrado: los dos esperan el bloqueo de Zonas, en ese orden.
        var (connection, transaction) = await FormsTestData.HoldLockAsync(factory, zonesKey);
        Task<HttpResponseMessage> saving, deleting;
        await using (connection)
        await using (transaction)
        {
            saving = owner.PutAsJsonAsync(path, SaveValue("Proveedores", catalog.Version, option, "P1", "Uno", catalog.Fields[0].Id, north), Ct);
            await FormsTestData.WaitForLockWaitersAsync(factory, zonesKey, 1);
            deleting = second.PutAsJsonAsync(zonesPath, new { name = "Zonas", isActive = true, version = zones.Version, deleteItems = new[] { north } }, Ct);
            await FormsTestData.WaitForLockWaitersAsync(factory, zonesKey, 2);
            Assert.False(saving.IsCompleted || deleting.IsCompleted, "Las dos esperan el bloqueo de Zonas.");
            await transaction.CommitAsync(Ct);
        }

        using (var saved = await saving) Assert.True(saved.StatusCode == HttpStatusCode.OK, await saved.Content.ReadAsStringAsync(Ct));
        using (var rejected = await deleting)
        {
            var body = await rejected.Content.ReadAsStringAsync(Ct);
            Assert.True(rejected.StatusCode == HttpStatusCode.Conflict, body);
            using var problem = JsonDocument.Parse(body);
            Assert.Equal(FormCatalogErrors.ItemInUseCode, problem.RootElement.GetProperty("code").GetString());
            Assert.Equal([FormCatalogErrors.UsedByOptions], problem.RootElement.GetProperty("uses").EnumerateArray().Select(use => use.GetString()));
        }

        Assert.Equal(["N", "S"], (await OptionsAsync(owner, zonesPath)).Select(zone => zone.Code));

        // Primero llega el campo nuevo de Clientes que toma sus valores de Rubros y detrás la baja de Rubros.
        var sectors = await FormsTestData.CreateManualAsync(factory, tenantId, "Rubros", ("F", "Ferretería"));
        var clients = await FormsTestData.CreateManualAsync(factory, tenantId, "Clientes", ("C1", "Uno"));
        var sectorsKey = AdvisoryLockKeys.For(tenantId, "forms-catalog", sectors.Id);
        (connection, transaction) = await FormsTestData.HoldLockAsync(factory, sectorsKey);
        Task<HttpResponseMessage> adding, deactivating;
        await using (connection)
        await using (transaction)
        {
            adding = owner.PutAsJsonAsync($"{FormsTestData.Catalogs}/{clients.Id:D}", new
            {
                name = "Clientes",
                isActive = true,
                version = clients.Version,
                fields = new[] { new { localId = "rubro", name = "Rubro", type = "Catalog", sourceCatalogId = sectors.Id, required = false, unique = false } },
            }, Ct);
            await FormsTestData.WaitForLockWaitersAsync(factory, sectorsKey, 1);
            deactivating = second.PutAsJsonAsync($"{FormsTestData.Catalogs}/{sectors.Id:D}",
                new { name = "Rubros", isActive = false, version = sectors.Version }, Ct);
            await FormsTestData.WaitForLockWaitersAsync(factory, sectorsKey, 2);
            Assert.False(adding.IsCompleted || deactivating.IsCompleted, "Las dos esperan el bloqueo de Rubros.");
            await transaction.CommitAsync(Ct);
        }

        using (var added = await adding) Assert.True(added.StatusCode == HttpStatusCode.OK, await added.Content.ReadAsStringAsync(Ct));
        using (var refused = await deactivating)
        {
            var body = await refused.Content.ReadAsStringAsync(Ct);
            Assert.True(refused.StatusCode == HttpStatusCode.Conflict, body);
            using var problem = JsonDocument.Parse(body);
            Assert.Equal(FormCatalogErrors.SourceInUseCode, problem.RootElement.GetProperty("code").GetString());
        }

        Assert.True(Value(await RunAsync(tenantId, service => service.GetAsync(sectors.Id, Ct))).IsActive);
    }

    [Fact]
    public async Task A_delete_waits_for_a_conditional_draft_and_rejects_the_catalog_item_it_uses()
    {
        var (ownerClient, tenantId, _) = await FormsTestData.BusinessAsync(factory, "Condiciones y opciones a la vez");
        using var owner = ownerClient;
        using var second = await FormsTestData.MemberAsync(factory, tenantId, Permissions.Forms.CatalogsManage);
        var zones = await FormsTestData.CreateManualAsync(factory, tenantId, "Zonas", ("N", "Norte"), ("S", "Sur"));
        var path = $"{FormsTestData.Catalogs}/{zones.Id:D}";
        var north = (await OptionsAsync(owner, path))[0].Id;
        var alias = Guid.CreateVersion7();
        using var draft = new HttpRequestMessage(HttpMethod.Post, FormsTestData.Forms)
        {
            Content = JsonContent.Create(new
            {
                name = "Inspección",
                audience = "Employees",
                submitLabel = "Enviar",
                questions = new object[]
                {
                    new { type = "Choice", required = true, label = "Zona", catalogId = zones.Id, clientFieldId = alias },
                    new { type = "ShortText", required = true, label = "Dirección", visibleIf = new[]
                        { new { fieldId = alias, @operator = "in", values = new[] { north.ToString("D") } } } },
                },
            }),
        };
        draft.Headers.Add("Idempotency-Key", Guid.CreateVersion7().ToString("D"));

        var key = AdvisoryLockKeys.For(tenantId, "forms-catalog", zones.Id);
        var (connection, transaction) = await FormsTestData.HoldLockAsync(factory, key);
        Task<HttpResponseMessage> saving, deleting;
        await using (connection)
        await using (transaction)
        {
            saving = owner.SendAsync(draft, Ct);
            await FormsTestData.WaitForLockWaitersAsync(factory, key, 1);
            deleting = second.PutAsJsonAsync(path,
                new { name = "Zonas", isActive = true, version = zones.Version, deleteItems = new[] { north } }, Ct);
            await FormsTestData.WaitForLockWaitersAsync(factory, key, 2);
            Assert.False(saving.IsCompleted || deleting.IsCompleted);
            await transaction.CommitAsync(Ct);
        }

        using (var saved = await saving)
            Assert.True(saved.StatusCode == HttpStatusCode.Created, await saved.Content.ReadAsStringAsync(Ct));
        using var rejected = await deleting;
        var body = await rejected.Content.ReadAsStringAsync(Ct);
        Assert.True(rejected.StatusCode == HttpStatusCode.Conflict, body);
        using var problem = JsonDocument.Parse(body);
        Assert.Equal(FormCatalogErrors.ItemInUseCode, problem.RootElement.GetProperty("code").GetString());
        Assert.Equal([FormCatalogErrors.UsedByForms], problem.RootElement.GetProperty("uses").EnumerateArray().Select(use => use.GetString()));
        Assert.Equal(["N", "S"], (await OptionsAsync(owner, path)).Select(zone => zone.Code));
    }

    [Fact]
    public async Task Applying_an_import_waits_for_its_source_lock_and_refuses_an_option_deleted_meanwhile()
    {
        var (first, tenantId, _) = await FormsTestData.BusinessAsync(factory, "Importar y fuente");
        using var owner = first;
        using var second = await FormsTestData.MemberAsync(factory, tenantId, Permissions.Forms.CatalogsManage);
        var zones = await FormsTestData.CreateManualAsync(factory, tenantId, "Zonas", ("N", "Norte"), ("S", "Sur"));
        var north = (await OptionsAsync(owner, $"{FormsTestData.Catalogs}/{zones.Id:D}"))[0].Id;
        var catalog = Value(await RunAsync(tenantId, service => service.CreateAsync(new CreateFormCatalogRequest("Proveedores", null,
            FormCatalogSource.Manual, null, [new FormCatalogItemInput(null, "p", "P1", "Uno", null, null, true)], null, null, null,
            [new FormCatalogFieldInput(null, "zona", null, "Zona", FormCatalogFieldType.Catalog, zones.Id, false, false, null, null, null)]),
            Ct))).Catalog;
        var path = $"{FormsTestData.Catalogs}/{catalog.Id:D}";
        var csv = System.Text.Encoding.UTF8.GetBytes("Código;Texto;Zona\r\nP1;Uno;Norte");

        string sha256;
        using (var previewForm = new MultipartFormDataContent
        {
            { new ByteArrayContent(csv), "file", "proveedores.csv" },
            { new StringContent("Replace"), "mode" },
            { new StringContent(catalog.Version.ToString(System.Globalization.CultureInfo.InvariantCulture)), "version" },
        })
        using (var previewResponse = await second.PostAsync($"{path}/imports/previews", previewForm, Ct))
        {
            var previewBody = await previewResponse.Content.ReadAsStringAsync(Ct);
            Assert.True(previewResponse.StatusCode == HttpStatusCode.OK, previewBody);
            using var previewDoc = JsonDocument.Parse(previewBody);
            Assert.Equal(0, previewDoc.RootElement.GetProperty("errors").GetProperty("totalCount").GetInt32());
            sha256 = previewDoc.RootElement.GetProperty("sha256").GetString()!;
        }

        var zonesKey = AdvisoryLockKeys.For(tenantId, "forms-catalog", zones.Id);
        var (connection, transaction) = await FormsTestData.HoldLockAsync(factory, zonesKey);
        Task<HttpResponseMessage> applying;
        using var applyForm = new MultipartFormDataContent
        {
            { new ByteArrayContent(csv), "file", "proveedores.csv" },
            { new StringContent("Replace"), "mode" },
            { new StringContent(catalog.Version.ToString(System.Globalization.CultureInfo.InvariantCulture)), "version" },
            { new StringContent(sha256), "sha256" },
        };
        using var applyRequest = new HttpRequestMessage(HttpMethod.Post, $"{path}/imports") { Content = applyForm };
        applyRequest.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
        await using (connection)
        await using (transaction)
        {
            applying = second.SendAsync(applyRequest, Ct);
            await FormsTestData.WaitForLockWaitersAsync(factory, zonesKey, 1);
            Assert.False(applying.IsCompleted, "Aplicar la importación espera el bloqueo de la fuente.");
            await using (var deleteNorth = new NpgsqlCommand("""
                SELECT set_config('app.tenant_id', @tenant, true);
                DELETE FROM tenant."FormCatalogItems" WHERE "Id" = @id;
                """, connection, transaction))
            {
                deleteNorth.Parameters.AddWithValue("tenant", tenantId.ToString());
                deleteNorth.Parameters.AddWithValue("id", north);
                await deleteNorth.ExecuteNonQueryAsync(Ct);
            }

            await transaction.CommitAsync(Ct);
        }

        using (var rejected = await applying)
        {
            var body = await rejected.Content.ReadAsStringAsync(Ct);
            Assert.True(rejected.StatusCode == HttpStatusCode.BadRequest, body);
            using var problem = JsonDocument.Parse(body);
            Assert.Equal(FormCatalogImportErrors.ConfirmationRequiredCode, problem.RootElement.GetProperty("code").GetString());
        }

        using var listed = await owner.GetFromJsonAsync<JsonDocument>($"{path}/items?pageSize=10", Ct);
        var fields = listed!.RootElement.GetProperty("items")[0].GetProperty("fields");
        Assert.False(fields.TryGetProperty(catalog.Fields[0].Id.ToString("D"), out _));
    }

    private static object SaveValue(string name, uint version, Guid itemId, string code, string text, Guid fieldId, Guid value) => new
    {
        name,
        isActive = true,
        version,
        items = new[] { new { itemId, code, text, isActive = true, fields = new Dictionary<string, string> { [fieldId.ToString()] = value.ToString() } } },
    };

    private static T Value<T>(Result<T> result)
    {
        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : null);
        return result.Value;
    }

    private async Task<T> RunAsync<T>(Guid tenantId, Func<IFormCatalogService, Task<T>> run)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        return await run(services.GetRequiredService<IFormCatalogService>());
    }

    private static object Save(uint version, Guid itemId, string direction) =>
        new { name = "Orden", isActive = true, version, moves = new[] { new { itemId, direction } } };

    // Las opciones por posición: el id y su código.
    private static async Task<(Guid Id, string Code)[]> OptionsAsync(HttpClient client, string path)
    {
        using var listed = await client.GetFromJsonAsync<JsonDocument>(path + "/items?pageSize=100", Ct);
        return [.. listed!.RootElement.GetProperty("items").EnumerateArray()
            .OrderBy(item => item.GetProperty("position").GetInt32())
            .Select(item => (item.GetProperty("id").GetGuid(), item.GetProperty("code").GetString()!))];
    }
}

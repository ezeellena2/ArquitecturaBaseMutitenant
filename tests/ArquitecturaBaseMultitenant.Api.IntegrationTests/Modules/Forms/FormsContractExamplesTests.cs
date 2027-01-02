using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Catalogs;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

/// <summary>
/// Los ejemplos de una corrida real de los catálogos (api-http, desde la E12): cada respuesta JSON de cada ruta y cada error de
/// negocio que documenta openapi.json, grabados en <c>docs/contracts/examples/forms.json</c>, que el front valida con zod estricto
/// (<c>npm run contracts:check</c>). La guarda <c>FormsContractExamplesCoverageTests</c> pide uno por cada respuesta.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed partial class FormsContractExamplesTests(ApiFactory factory)
{
    private const string Root = FormsTestData.Catalogs;
    private const string WithId = Root + "/{id}";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly ContractExampleRecorder _recorder = new("forms.json");
    private HttpClient _client = null!;

    [Fact]
    public async Task A_real_run_records_every_response_and_business_error_of_the_catalogs()
    {
        // Con el tope del cuerpo de Kestrel, que TestServer no trae: el 413 del alta de más de 512 KiB sale como en producción.
        var channel = new FormPublicationsTests.FakeFormChannel();
        var storage = new FormPublicationsTests.SwitchingFileStorage { IsConfigured = true };
        var clock = new ControllableClock();
        using var host = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Forms:MetaCalls:PerOrganizationPerMinute", "3");
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton<IStartupFilter>(new KestrelRequestFeatures());
                services.RemoveAll<IStructuredFormChannel>();
                services.AddScoped<IStructuredFormChannel>(_ => channel);
                services.RemoveAll<IFileStorageStatus>();
                services.AddSingleton<IFileStorageStatus>(storage);
                services.RemoveAll<TimeProvider>();
                services.AddSingleton<TimeProvider>(clock);
            });
        });
        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, host, "Ejemplos de catálogos");
        using var http = client;
        _client = client;
        using (var me = await client.GetFromJsonAsync<JsonDocument>("/api/me", Ct))
            if (me!.RootElement.GetProperty("displayName").GetString() is { Length: > 0 } ownerName) _recorder.Replace(ownerName, "Laura Ríos");
        var companyId = await OrganizationJourney.CreateCompanyAsync(client, "Sucursal Norte", Ct);
        await OrganizationJourney.AddNamedMemberAsync(factory, tenantId, "Ana Gómez", Ct);

        // Las fuentes con filtros.
        await GetAsync("La fuente «Miembros»", Root + "/sources/members", Root + "/sources/members");
        var roles = await GetAsync("Roles", Root + "/sources/members/roles", Root + "/sources/members/roles?pageSize=10");
        var roleId = roles.GetProperty("items")[0].GetProperty("id").GetGuid();
        await GetAsync("Roles con un orden que no existe", Root + "/sources/members/roles", Root + "/sources/members/roles?sort=text");
        await GetAsync("Empresas", Root + "/sources/members/companies", Root + "/sources/members/companies");
        await GetAsync("Empresas con un orden que no existe", Root + "/sources/members/companies", Root + "/sources/members/companies?sort=text");
        await GetAsync("Etiquetas de los contactos", Root + "/sources/contacts/tags", Root + "/sources/contacts/tags");
        await GetAsync("Etiquetas con un orden que no existe", Root + "/sources/contacts/tags", Root + "/sources/contacts/tags?sort=text");
        var samples = await GetAsync("Personas de ejemplo", Root + "/sample-members", Root + "/sample-members?search=Ana");
        var memberId = samples.GetProperty("items")[0].GetProperty("memberId").GetGuid();
        await GetAsync("Personas de ejemplo con un orden que no existe", Root + "/sample-members", Root + "/sample-members?sort=text");
        await GetAsync("Clientes de ejemplo", Root + "/sample-contacts", Root + "/sample-contacts");
        await GetAsync("Clientes de ejemplo con un orden que no existe", Root + "/sample-contacts", Root + "/sample-contacts?sort=text");

        object Filters(string column = MembersCatalogSource.Company) => new
        {
            sourceVersion = MembersCatalogSource.Version,
            conditions = new[] { new { column, @operator = FormCatalogOperators.HasAny, values = new[] { companyId.ToString() } } },
            excludeRecipient = true,
            detail = MembersCatalogSource.Role,
            sort = new { column = MembersCatalogSource.Name, descending = false },
        };
        object ContactFilters() => new
        {
            sourceVersion = ContactsCatalogSource.Version,
            conditions = new[] { new { column = ContactsCatalogSource.Tags, @operator = FormCatalogOperators.HasAny, values = new[] { "VIP" } } },
            excludeRecipient = false,
        };

        // La vista previa de unos filtros sin guardar.
        const string Previews = Root + "/previews";
        await PostAsync("Vista previa", Previews, Previews, new
        {
            source = "Members",
            filters = new
            {
                sourceVersion = MembersCatalogSource.Version,
                conditions = new[] { new { column = MembersCatalogSource.Name, @operator = FormCatalogOperators.Contains, values = new[] { "Gómez" } } },
                excludeRecipient = false,
                detail = MembersCatalogSource.Company,
            },
            sampleMemberId = memberId,
        });
        await PostAsync("Vista previa sin la persona de ejemplo", Previews, Previews, new { source = "Members", filters = Filters() });
        await PostAsync("Vista previa con una columna que la fuente no tiene", Previews, Previews,
            new { source = "Members", filters = Filters(column: "email"), sampleMemberId = memberId });
        await PostAsync("Vista previa con una persona de ejemplo que no está", Previews, Previews,
            new { source = "Members", filters = Filters(), sampleMemberId = Guid.NewGuid() });
        await PostAsync("Vista previa con un cliente de ejemplo que no está", Previews, Previews,
            new { source = "Contacts", filters = ContactFilters(), sampleContactId = Guid.NewGuid() });
        await PostAsync("Vista previa sin origen", Previews, Previews, new { filters = Filters(), sampleMemberId = memberId });

        // El alta.
        var created = await PostAsync("Alta a mano", Root, Root, new
        {
            name = "Talles",
            description = "Los talles de la ropa de trabajo",
            source = "Manual",
            items = new object[]
            {
                new { localId = "n1", code = "S", text = "Chico", isActive = true },
                new { localId = "n2", code = "M", text = "Mediano", detail = "El más pedido", isActive = true },
                new { localId = "n3", code = "L", text = "Grande", isActive = true },
            },
        }, idempotent: true);
        var catalogId = created.GetProperty("catalog").GetProperty("id").GetGuid();
        var catalogVersion = created.GetProperty("catalog").GetProperty("version").GetUInt32();
        var members = await PostAsync("Alta de miembros con filtros", Root, Root,
            new { name = "Equipo del Norte", source = "Members", filters = Filters(), sampleMemberId = memberId }, idempotent: true);
        var membersId = members.GetProperty("catalog").GetProperty("id").GetGuid();
        var openMembers = await PostAsync("Alta de miembros sin condiciones", Root, Root, new
        {
            name = "Todo el equipo",
            source = "Members",
            filters = new { sourceVersion = MembersCatalogSource.Version, conditions = Array.Empty<object>(), excludeRecipient = false },
        }, idempotent: true);
        var contacts = await PostAsync("Alta de contactos", Root, Root, new
        {
            name = "Clientes VIP",
            source = "Contacts",
            filters = new { sourceVersion = ContactsCatalogSource.Version, conditions = Array.Empty<object>(), excludeRecipient = false },
        }, idempotent: true);
        var typed = await PostAsync("Alta con valores enteros", Root, Root, new
        {
            name = "Cuotas",
            source = "Manual",
            valueType = "WholeNumber",
            items = new[] { new { localId = "n1", code = "3", text = "Tres cuotas", value = "3", isActive = true } },
        }, idempotent: true);
        await PostAsync("Alta con un código repetido", Root, Root, Manual(("A", "Uno"), ("A", "Otro")), idempotent: true);
        await PostAsync("Alta con una columna que la fuente no tiene", Root, Root,
            new { name = "Mal filtrado", source = "Members", filters = Filters(column: "email"), sampleMemberId = memberId }, idempotent: true);
        await PostAsync("Alta con un detalle de más de 300 caracteres", Root, Root, new
        {
            name = "Detalle largo",
            source = "Manual",
            items = new[] { new { localId = "n1", code = "A", text = "Uno", detail = new string('d', 301), isActive = true } },
        }, idempotent: true);
        await PostAsync("Alta con un texto de más de 30 caracteres", Root, Root, Manual(("A", new string('t', 31))), idempotent: true);
        await PostAsync("Alta con un cliente de ejemplo que no está", Root, Root,
            new { name = "Clientes", source = "Contacts", filters = ContactFilters(), sampleContactId = Guid.NewGuid() }, idempotent: true);
        await PostAsync("Alta con una persona de ejemplo que no está", Root, Root,
            new { name = "Equipo", source = "Members", filters = Filters(), sampleMemberId = Guid.NewGuid() }, idempotent: true);
        await PostAsync("Alta de miembros con condiciones y sin persona de ejemplo", Root, Root,
            new { name = "Equipo", source = "Members", filters = Filters() }, idempotent: true);
        await PostAsync("Alta con un valor que no es un número entero", Root, Root, new
        {
            name = "Cuotas",
            source = "Manual",
            valueType = "WholeNumber",
            items = new[] { new { localId = "n1", code = "A", text = "Uno", value = "tres", isActive = true } },
        }, idempotent: true);
        await PostAsync("Alta sin el valor de una opción", Root, Root, new
        {
            name = "Cuotas",
            source = "Manual",
            valueType = "WholeNumber",
            items = new[] { new { localId = "n1", code = "A", text = "Uno", isActive = true } },
        }, idempotent: true);
        await PostAsync("Alta sin nombre", Root, Root, new { source = "Manual" }, idempotent: true);
        await PostAsync("Alta de miembros con opciones", Root, Root,
            new { name = "Equipo", source = "Members", filters = Filters(), sampleMemberId = memberId, items = Manual(("A", "Uno")).Items },
            idempotent: true);
        await PostAsync("Alta con un cuerpo de más de 512 KiB", Root, Root,
            new { name = "Grande", description = new string('x', (int)FormCatalogLimits.MaxSaveRequestBytes + 1_024), source = "Manual" }, idempotent: true);

        // El listado, su resumen, el detalle y las opciones.
        await GetAsync("Listado", Root, Root + "?sort=name");
        await GetAsync("Listado con un orden que no existe", Root, Root + "?sort=color");
        await GetAsync("Resumen del listado", Root + "/filter-counts", Root + "/filter-counts");
        await GetAsync("Detalle", WithId, $"{Root}/{catalogId}");
        await GetAsync("Detalle de miembros", WithId, $"{Root}/{membersId}");
        await GetAsync("Detalle de un catálogo que no está", WithId, $"{Root}/{Guid.NewGuid()}");
        var items = await GetAsync("Opciones", WithId + "/items", $"{Root}/{catalogId}/items?status=All");
        var firstItem = items.GetProperty("items")[0].GetProperty("id").GetGuid();
        await GetAsync("Opciones con un tamaño de página que no existe", WithId + "/items", $"{Root}/{catalogId}/items?pageSize=7");
        await GetAsync("Opciones de un catálogo que no está", WithId + "/items", $"{Root}/{Guid.NewGuid()}/items");

        // «Como si lo recibiera» y el máximo por persona de una pregunta, con sus filtros sin guardar (E16).
        const string OfferPreviews = WithId + "/offer-previews";
        const string OfferMaximums = WithId + "/offer-maximums";
        var noValue = new[] { new { fieldId = Guid.NewGuid(), mode = "fixed" } };
        await PostAsync("Como si lo recibiera", OfferPreviews, $"{Root}/{catalogId}/offer-previews",
            new { sampleMemberId = memberId, multiple = false, filters = Array.Empty<object>() });
        await PostAsync("Como si lo recibiera en un catálogo que no está", OfferPreviews, $"{Root}/{Guid.NewGuid()}/offer-previews",
            new { filters = Array.Empty<object>() });
        await PostAsync("Como si lo recibiera con una persona de ejemplo que no está", OfferPreviews, $"{Root}/{catalogId}/offer-previews",
            new { sampleMemberId = Guid.NewGuid(), filters = Array.Empty<object>() });
        await PostAsync("Como si lo recibiera con un filtro fijo sin valor", OfferPreviews, $"{Root}/{catalogId}/offer-previews",
            new { sampleMemberId = memberId, filters = noValue });
        await PostAsync("Como si lo recibiera con una presentación vacía", OfferPreviews, $"{Root}/{catalogId}/offer-previews",
            new { sampleMemberId = memberId, presentation = new { title = Array.Empty<string>(), description = Array.Empty<string>() } });
        await PostAsync("Máximo por persona", OfferMaximums, $"{Root}/{catalogId}/offer-maximums",
            new { multiple = false, filters = Array.Empty<object>() });
        await PostAsync("Máximo por persona de un catálogo que no está", OfferMaximums, $"{Root}/{Guid.NewGuid()}/offer-maximums",
            new { filters = Array.Empty<object>() });
        await PostAsync("Máximo por persona con un filtro fijo sin valor", OfferMaximums, $"{Root}/{catalogId}/offer-maximums",
            new { filters = noValue });
        await PostAsync("Máximo por persona con más de 20 filtros", OfferMaximums, $"{Root}/{catalogId}/offer-maximums",
            new { filters = Enumerable.Range(0, FormRecipientFilterLimits.MaxFilters + 1).Select(_ => new { fieldId = Guid.NewGuid(), mode = "fixed", value = "Norte" }) });

        // Guardar todo junto.
        var saved = await PutAsync("Guardar", catalogId, new
        {
            name = "Talles de ropa",
            description = "Los talles de la ropa de trabajo",
            isActive = true,
            version = catalogVersion,
            items = new object[] { new { localId = "n4", code = "XL", text = "Muy grande", isActive = true } },
        });
        catalogVersion = saved.GetProperty("version").GetUInt32();
        object Save(object? items = null, object? moves = null, object? deleteItems = null, uint? version = null, bool isActive = true) => new
        {
            name = "Talles de ropa",
            isActive,
            version = version ?? catalogVersion,
            items,
            moves,
            deleteItems,
        };
        await PutAsync("Guardar con un código repetido", catalogId, Save(items: new[] { Item("S", "Otro chico") }));
        await PutAsync("Guardar con un detalle de más de 300 caracteres", catalogId,
            Save(items: new[] { new { localId = "n9", code = "XS", text = "Muy chico", detail = new string('d', 301), isActive = true } }));
        await PutAsync("Guardar con un texto de más de 30 caracteres", catalogId, Save(items: new[] { Item("XS", new string('t', 31)) }));
        await PutAsync("Guardar sin el estado", catalogId, new { name = "Talles de ropa", version = catalogVersion });
        await PutAsync("Guardar borrando una opción que no está", catalogId, Save(deleteItems: new[] { Guid.NewGuid() }));
        await PutAsync("Guardar un catálogo que no está", Guid.NewGuid(), Save());
        await PutAsync("Guardar subiendo la primera opción", catalogId, Save(moves: new[] { new { itemId = firstItem, direction = "Up" } }));
        await PutAsync("Guardar con filtros un catálogo a mano", catalogId, new
        {
            name = "Talles de ropa",
            isActive = true,
            version = catalogVersion,
            filters = Filters(),
            sampleMemberId = memberId,
        });
        await PutAsync("Guardar con una versión vieja", catalogId, Save(version: 1));

        // Los campos de las opciones (E13): el alta y el guardado con campos, valores y presentación, y sus errores.
        static object NewField(string localId, string name, string type, bool unique = false, string? key = null, string? min = null) =>
            new { localId, key, name, type, required = false, unique, min };
        await PostAsync("Alta con más de 20 campos", Root, Root, new
        {
            name = "Muchos campos",
            source = "Manual",
            fields = Enumerable.Range(1, 21).Select(index => NewField($"f{index}", $"Campo {index}", "Text")).ToArray(),
        }, idempotent: true);
        await PostAsync("Alta con dos campos con la misma clave", Root, Root, new
        {
            name = "Claves",
            source = "Manual",
            fields = new[] { NewField("f1", "CUIT", "Text", key: "cuit"), NewField("f2", "Cuit", "Text", key: "cuit") },
        }, idempotent: true);
        await PostAsync("Alta con un mínimo en un campo de texto", Root, Root, new
        {
            name = "Reglas",
            source = "Manual",
            fields = new[] { NewField("f1", "Nombre", "Text", min: "1") },
        }, idempotent: true);
        await PostAsync("Alta sin nada en el título de WhatsApp", Root, Root, new
        {
            name = "Presentación",
            source = "Manual",
            presentation = new { title = Array.Empty<string>(), description = new[] { "detail" } },
        }, idempotent: true);
        var suppliers = await PostAsync("Alta con campos", Root, Root, new
        {
            name = "Proveedores",
            source = "Manual",
            items = new[] { Item("P1", "Acme"), Item("P2", "Delta") },
            fields = new[] { NewField("cuit", "CUIT", "Text", unique: true), NewField("plazo", "Plazo de pago", "WholeNumber") },
            presentation = new { title = new[] { "text" }, description = new[] { "detail" } },
        }, idempotent: true);
        var suppliersId = suppliers.GetProperty("catalog").GetProperty("id").GetGuid();
        var supplierFields = suppliers.GetProperty("catalog").GetProperty("fields");
        var (cuit, plazo) = (supplierFields[0].GetProperty("id").GetGuid(), supplierFields[1].GetProperty("id").GetGuid());
        Guid[] supplierItems;
        using (var listed = await _client.GetFromJsonAsync<JsonDocument>($"{Root}/{suppliersId}/items", Ct))
            supplierItems = [.. listed!.RootElement.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("id").GetGuid())];
        var supplierVersion = suppliers.GetProperty("catalog").GetProperty("version").GetUInt32();
        object Supplier(int index, Dictionary<string, object?> values) =>
            new { itemId = supplierItems[index], code = index == 0 ? "P1" : "P2", text = index == 0 ? "Acme" : "Delta", isActive = true, fields = values };
        // Los dos campos guardados, con el CUIT ya obligatorio, más uno nuevo.
        object[] KeptAnd(object added) =>
        [
            new { id = cuit, key = supplierFields[0].GetProperty("key").GetString(), name = "CUIT", type = "Text", required = true, unique = true },
            new { id = plazo, key = supplierFields[1].GetProperty("key").GetString(), name = "Plazo de pago", type = "WholeNumber", required = false, unique = false },
            added,
        ];
        object SaveSuppliers(object? items = null, object? fields = null, object? presentation = null) =>
            new { name = "Proveedores", isActive = true, version = supplierVersion, items, fields, presentation };
        supplierVersion = (await PutAsync("Guardar los valores de los campos", suppliersId, SaveSuppliers(items: new[]
        {
            Supplier(0, new() { [cuit.ToString()] = "20-12345678-6", [plazo.ToString()] = "30" }),
            Supplier(1, new() { [cuit.ToString()] = "30-71234567-1" }),
        }))).GetProperty("version").GetUInt32();
        var withZone = await PutAsync("Guardar un campo obligatorio y uno nuevo", suppliersId, SaveSuppliers(fields: KeptAnd(NewField("zona", "Zona", "Text"))));
        supplierVersion = withZone.GetProperty("version").GetUInt32();
        var zona = withZone.GetProperty("fieldIdentityMap")[0].GetProperty("fieldId").GetGuid();
        // El detalle y las opciones con sus campos (B9): con solo la zona en el título de WhatsApp, el de las dos opciones queda
        // vacío; e ids nombra las opciones que se quieren, como el combo de una fuente.
        supplierVersion = (await PutAsync("Guardar el título de WhatsApp con un campo", suppliersId, SaveSuppliers(presentation: new
        {
            title = new[] { "field:" + zona.ToString("D") },
            description = new[] { "text" },
        }))).GetProperty("version").GetUInt32();
        await GetAsync("Detalle con campos", WithId, $"{Root}/{suppliersId}");
        await GetAsync("Opciones con campos", WithId + "/items", $"{Root}/{suppliersId}/items");
        await GetAsync("Opciones nombradas por su identidad", WithId + "/items", $"{Root}/{suppliersId}/items?ids={supplierItems[1]:D}");
        await GetAsync("Opciones con más de 100 identidades", WithId + "/items", $"{Root}/{suppliersId}/items?"
            + string.Join('&', Enumerable.Range(0, FormCatalogLimits.MaxItemIds + 1).Select(_ => $"ids={Guid.NewGuid():D}")));
        await PutAsync("Guardar un valor que no es del tipo del campo", suppliersId,
            SaveSuppliers(items: new[] { Supplier(0, new() { [plazo.ToString()] = "treinta" }) }));
        await PutAsync("Guardar sin el valor de un campo obligatorio", suppliersId,
            SaveSuppliers(items: new[] { Supplier(0, new() { [cuit.ToString()] = null }) }));
        await PutAsync("Guardar un valor único que ya tiene otra opción", suppliersId,
            SaveSuppliers(items: new[] { Supplier(1, new() { [cuit.ToString()] = "20-12345678-6" }) }));
        await PutAsync("Guardar más de 20 campos", suppliersId,
            SaveSuppliers(fields: Enumerable.Range(1, 21).Select(index => NewField($"f{index}", $"Campo {index}", "Text")).ToArray()));
        await PutAsync("Guardar un campo nuevo con una clave que ya se usa", suppliersId,
            SaveSuppliers(fields: KeptAnd(NewField("otro", "Otro CUIT", "Text", key: "cuit"))));
        await PutAsync("Guardar un mínimo en un campo de texto", suppliersId,
            SaveSuppliers(fields: KeptAnd(NewField("nombre", "Nombre", "Text", min: "1"))));
        await PutAsync("Guardar un campo que no existe en WhatsApp", suppliersId, SaveSuppliers(presentation: new
        {
            title = new[] { "text", "field:" + Guid.NewGuid().ToString("D") },
            description = new[] { "detail" },
        }));
        // Cambiar el tipo o una regla de un campo guardado (B5): lo que no convierte, lo que no cumple la regla nueva y las opciones
        // activas sin valor al volverlo obligatorio.
        object Saved(Guid id, int index, string name, string type, bool required = false, bool unique = false, string? min = null) =>
            new { id, key = index < 2 ? supplierFields[index].GetProperty("key").GetString() : "zona", name, type, required, unique, min };
        object[] SavedFields(object? cuitField = null, object? plazoField = null, object? zoneField = null) =>
        [
            cuitField ?? Saved(cuit, 0, "CUIT", "Text", required: true, unique: true),
            plazoField ?? Saved(plazo, 1, "Plazo de pago", "WholeNumber"),
            zoneField ?? Saved(zona, 2, "Zona", "Text"),
        ];
        await PutAsync("Guardar un cambio de tipo con valores que no convierten", suppliersId,
            SaveSuppliers(fields: SavedFields(cuitField: Saved(cuit, 0, "CUIT", "WholeNumber", required: true, unique: true))));
        await PutAsync("Guardar una regla nueva que no cumplen los valores", suppliersId,
            SaveSuppliers(fields: SavedFields(plazoField: Saved(plazo, 1, "Plazo de pago", "WholeNumber", min: "45"))));
        await PutAsync("Guardar un campo obligatorio con opciones activas sin valor", suppliersId,
            SaveSuppliers(fields: SavedFields(zoneField: Saved(zona, 2, "Zona", "Text", required: true))));
        // Quitar un campo con valores y proteger una fuente (B6): el plazo de Acme se quita sin confirmarlo, y «Zonas» es la fuente
        // del campo de «Clientes», cuya opción tiene a Norte como valor.
        await PutAsync("Guardar quitando un campo con valores sin confirmarlo", suppliersId,
            SaveSuppliers(fields: new[] { Saved(cuit, 0, "CUIT", "Text", required: true, unique: true), Saved(zona, 2, "Zona", "Text") }));
        var zones = await FormsTestData.CreateManualAsync(factory, tenantId, "Zonas", ("N", "Norte"), ("S", "Sur"));
        Guid north;
        using (var listed = await _client.GetFromJsonAsync<JsonDocument>($"{Root}/{zones.Id}/items", Ct))
            north = listed!.RootElement.GetProperty("items")[0].GetProperty("id").GetGuid();
        using (var create = new HttpRequestMessage(HttpMethod.Post, Root)
        {
            Content = JsonContent.Create(new
            {
                name = "Clientes",
                source = "Manual",
                items = new[] { Item("C1", "Kiosco") },
                fields = new[] { new { localId = "zona", name = "Zona", type = "Catalog", sourceCatalogId = zones.Id, required = false, unique = false } },
            }),
        })
        {
            create.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
            using var answered = await _client.SendAsync(create, Ct);
            Assert.True(answered.StatusCode == HttpStatusCode.Created, await answered.Content.ReadAsStringAsync(Ct));
            using var body = JsonDocument.Parse(await answered.Content.ReadAsStringAsync(Ct));
            var customers = body.RootElement.GetProperty("catalog");
            var customersId = customers.GetProperty("id").GetGuid();
            Guid kiosk;
            using (var listed = await _client.GetFromJsonAsync<JsonDocument>($"{Root}/{customersId}/items", Ct))
                kiosk = listed!.RootElement.GetProperty("items")[0].GetProperty("id").GetGuid();
            await PutAsync(null, customersId, new
            {
                name = "Clientes",
                isActive = true,
                version = customers.GetProperty("version").GetUInt32(),
                items = new[]
                {
                    new
                    {
                        itemId = kiosk, code = "C1", text = "Kiosco", isActive = true,
                        fields = new Dictionary<string, object?> { [customers.GetProperty("fields")[0].GetProperty("id").GetString()!] = north.ToString("D") },
                    },
                },
            });
        }
        await PutAsync("Guardar borrando una opción que usa otra", zones.Id, new
        {
            name = "Zonas",
            isActive = true,
            version = zones.Version,
            deleteItems = new[] { north },
        });
        await PutAsync("Dar de baja un catálogo que es la fuente de un campo", zones.Id, new
        {
            name = "Zonas",
            isActive = false,
            version = zones.Version,
        });
        var membersVersion = members.GetProperty("catalog").GetProperty("version").GetUInt32();
        await PutAsync("Guardar con una columna que la fuente no tiene", membersId, new
        {
            name = "Equipo del Norte",
            isActive = true,
            version = membersVersion,
            filters = Filters(column: "email"),
        });
        await PutAsync("Guardar con una persona de ejemplo que no está", membersId, new
        {
            name = "Equipo del Norte",
            isActive = true,
            version = membersVersion,
            filters = Filters(),
            sampleMemberId = Guid.NewGuid(),
        });
        var openMembersCatalog = openMembers.GetProperty("catalog");
        await PutAsync("Guardar condiciones sin persona de ejemplo", openMembersCatalog.GetProperty("id").GetGuid(), new
        {
            name = "Todo el equipo",
            isActive = true,
            version = openMembersCatalog.GetProperty("version").GetUInt32(),
            filters = Filters(),
        });
        var contactsCatalog = contacts.GetProperty("catalog");
        await PutAsync("Guardar con un cliente de ejemplo que no está", contactsCatalog.GetProperty("id").GetGuid(), new
        {
            name = "Clientes VIP",
            isActive = true,
            version = contactsCatalog.GetProperty("version").GetUInt32(),
            filters = ContactFilters(),
            sampleContactId = Guid.NewGuid(),
        });
        var typedCatalog = typed.GetProperty("catalog");
        var typedId = typedCatalog.GetProperty("id").GetGuid();
        var typedVersion = typedCatalog.GetProperty("version").GetUInt32();
        await PutAsync("Guardar un valor que no es un número entero", typedId, new
        {
            name = "Cuotas",
            isActive = true,
            version = typedVersion,
            items = new[] { new { localId = "n2", code = "6", text = "Seis cuotas", value = "seis", isActive = true } },
        });
        await PutAsync("Guardar sin el valor de una opción", typedId, new
        {
            name = "Cuotas",
            isActive = true,
            version = typedVersion,
            items = new[] { Item("6", "Seis cuotas") },
        });
        var inactive = await FormsTestData.CreateManualAsync(factory, tenantId, "Viejo", ("A", "Uno"));
        var inactiveVersion = (await PutAsync(null, inactive.Id, new { name = "Viejo", isActive = false, version = inactive.Version }))
            .GetProperty("version").GetUInt32();
        await PutAsync("Guardar opciones de un catálogo dado de baja", inactive.Id, new
        {
            name = "Viejo",
            isActive = false,
            version = inactiveVersion,
            items = new[] { Item("B", "Dos") },
        });
        var full = await FormsTestData.CreateManualAsync(factory, tenantId, "Lleno",
            [.. Enumerable.Range(1, FormCatalogLimits.MaxItems).Select(index => ($"C{index}", $"Opción {index}"))]);
        await PutAsync("Guardar una opción más en un catálogo con 10.000", full.Id, new
        {
            name = "Lleno",
            isActive = true,
            version = full.Version,
            items = new[] { Item("NUEVA", "Una más") },
        });

        // Importar: lo pegado viaja como un CSV.
        var pasted = Csv("\"Code\",\"Text\"", "\"XXL\",\"Enorme\"");
        var review = await PreviewAsync("Revisar lo pegado", catalogId, pasted, "Append", catalogVersion);
        var sha = review.GetProperty("sha256").GetString()!;
        catalogVersion = review.GetProperty("version").GetUInt32();
        var withErrors = Csv("\"Code\",\"Text\"", "\"XS\",\"Muy chico\"", "\"XS\",\"Repetido\"");
        await PreviewAsync("Revisar con una fila con errores", catalogId, withErrors, "Append", catalogVersion);
        await PreviewAsync("Revisar un archivo que no es una planilla", catalogId, "no es una planilla"u8.ToArray(), "Replace", catalogVersion,
            fileName: "opciones.xlsx");
        var oversizedImport = new byte[Application.Models.Common.SpreadsheetLimits.MaxRequestBytes + 1024];
        Array.Fill(oversizedImport, (byte)'a');
        await PreviewAsync("Revisar un archivo de más de 11 MiB", catalogId, oversizedImport, "Replace", catalogVersion,
            fileName: "grande.csv");
        await PreviewAsync("Revisar sin el modo", catalogId, pasted, null, catalogVersion);
        await PreviewAsync("Revisar en un catálogo que no está", Guid.NewGuid(), pasted, "Append", catalogVersion);
        await PreviewAsync("Revisar en un catálogo dado de baja", inactive.Id, pasted, "Append", inactiveVersion);
        await PreviewAsync("Revisar en un catálogo de miembros", membersId, pasted, "Append", membersVersion);
        await PreviewAsync("Revisar con una versión vieja", catalogId, pasted, "Append", 1);
        await using (await TakeAsync(tenantId, ownerId, FormWorkLeaseKind.Export))
        {
            await PreviewAsync("Revisar con otra operación de archivo en curso", catalogId, pasted, "Append", catalogVersion);
            await ApplyAsync("Aplicar con otra operación de archivo en curso", catalogId, pasted, "Append", sha, catalogVersion);
            await GetAsync("Exportar con otra operación de archivo en curso", WithId + "/export", $"{Root}/{catalogId}/export");
        }
        await using (await TakeAsync(tenantId, Guid.NewGuid(), FormWorkLeaseKind.Preview))
        await using (await TakeAsync(tenantId, Guid.NewGuid(), FormWorkLeaseKind.Export))
        {
            await PreviewAsync("Revisar con la organización sin lugar", catalogId, pasted, "Append", catalogVersion);
            await ApplyAsync("Aplicar con la organización sin lugar", catalogId, pasted, "Append", sha, catalogVersion);
            await GetAsync("Exportar con la organización sin lugar", WithId + "/export", $"{Root}/{catalogId}/export");
        }

        var errorsReview = await PreviewAsync(null, catalogId, withErrors, "Append", catalogVersion);
        await ApplyAsync("Aplicar filas con errores sin confirmarlas", catalogId, withErrors, "Append",
            errorsReview.GetProperty("sha256").GetString()!, catalogVersion);
        await ApplyAsync("Aplicar un archivo que no es una planilla", catalogId, "no es una planilla"u8.ToArray(), "Replace", sha, catalogVersion,
            fileName: "opciones.xlsx");
        await ApplyAsync("Aplicar un archivo de más de 11 MiB", catalogId, oversizedImport, "Replace", sha, catalogVersion,
            fileName: "grande.csv");
        await ApplyAsync("Aplicar sin el SHA-256 de la revisión", catalogId, pasted, "Append", null, catalogVersion);
        await ApplyAsync("Aplicar en un catálogo que no está", Guid.NewGuid(), pasted, "Append", sha, catalogVersion);
        await ApplyAsync("Aplicar en un catálogo dado de baja", inactive.Id, pasted, "Append", sha, inactiveVersion);
        await ApplyAsync("Aplicar en un catálogo de miembros", membersId, pasted, "Append", sha, membersVersion);
        await ApplyAsync("Aplicar otro archivo que el revisado", catalogId, withErrors, "Append", sha, catalogVersion);
        await ApplyAsync("Aplicar con una versión vieja", catalogId, pasted, "Append", sha, 1);
        var fullReview = await PreviewAsync(null, full.Id, pasted, "Append", full.Version);
        await ApplyAsync("Aplicar una opción más en un catálogo con 10.000", full.Id, pasted, "Append",
            fullReview.GetProperty("sha256").GetString()!, full.Version);
        await ApplyAsync("Aplicar lo revisado", catalogId, pasted, "Append", sha, catalogVersion);

        // Exportar y la plantilla: el archivo no es JSON y no se graba; sus errores sí.
        await GetAsync("Exportar un catálogo que no está", WithId + "/export", $"{Root}/{Guid.NewGuid()}/export");
        await GetAsync("Exportar un catálogo de miembros", WithId + "/export", $"{Root}/{membersId}/export");
        await GetAsync("Plantilla de un tipo que no existe", Root + "/template", Root + "/template?valueType=9");
        await GetAsync("Plantilla de un catálogo que no está", Root + "/template", $"{Root}/template?catalogId={Guid.NewGuid()}");
        using (var template = await _client.GetAsync(Root + "/template?valueType=Date", Ct))
        {
            Assert.Equal(HttpStatusCode.OK, template.StatusCode);
            Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", template.Content.Headers.ContentType?.MediaType);
            Assert.Equal("attachment", template.Content.Headers.ContentDisposition?.DispositionType);
            Assert.NotEmpty(await template.Content.ReadAsByteArrayAsync(Ct));
        }

        await RecordFormDefinitionExamplesAsync(
            host.Services,
            channel,
            clock,
            suppliersId,
            supplierVersion,
            cuit,
            supplierFields[0].GetProperty("key").GetString()!,
            plazo,
            supplierFields[1].GetProperty("key").GetString()!,
            zona,
            inactive.Id,
            full.Id);

        await RecordFormRecordExamplesAsync(host.Services, clock, tenantId, ownerId, suppliersId, supplierItems[0], supplierItems[1], plazo);
        await RecordPersonDataExamplesAsync(tenantId, ownerId, memberId);
        await RecordFormLifecycleExamplesAsync(channel, tenantId, ownerId);
        var photoForm = await RecordFormFileChecksAsync(host.Services, tenantId, storage);
        await RecordFormFileRecordAsync(host.Services, channel, clock, tenantId, ownerId, photoForm);
        await RecordFormFileSettingsAsync(host, tenantId);

        await RecordFormLogicExamplesAsync();
        await RecordFormEntryExamplesAsync();
        await RecordApprovalExamplesAsync();
        await RecordRuleDesignExamplesAsync();
        await RecordLibraryPlatformExamplesAsync();
        await RecordLibraryOrganizationExamplesAsync();
        await new FormTemplateUseTests(factory).VerifyCopyAsync(_recorder);

        await RecordIconExamplesAsync();
        await RecordAssistantExamplesAsync();
        _recorder.AppendSection(_assistantExamples);
        _recorder.Publish();
    }

    private async Task RecordFormDefinitionExamplesAsync(
        IServiceProvider hostServices,
        FormPublicationsTests.FakeFormChannel channel,
        ControllableClock clock,
        Guid suppliersId,
        uint supplierVersion,
        Guid cuitFieldId,
        string cuitKey,
        Guid plazoFieldId,
        string plazoKey,
        Guid zonaFieldId,
        Guid inactiveCatalogId,
        Guid fullCatalogId)
    {
        const string FormsRoot = FormsTestData.Forms;
        const string FormWithId = FormsRoot + "/{id}";
        const string FormDraftPath = FormWithId + "/draft";

        var createdForm = await PostAsync("Alta de formulario con su primer borrador", FormsRoot, FormsRoot, new
        {
            name = "Visita a cliente",
            audience = "Both",
            submitLabel = "Enviar",
            questions = new object[]
            {
                new { type = "ShortText", label = "Cliente", required = true, maxLength = 80 },
                new
                {
                    type = "MultiChoice",
                    label = "Fallas",
                    help = "Elegí hasta 3",
                    required = true,
                    minSelections = 1,
                    maxSelections = 3,
                    options = new object[]
                    {
                        new { label = "Frío" },
                        new { label = "Ruido" },
                        new { label = "Puerta" },
                    },
                },
            },
            titles = new object[] { new { text = "Resultado de la visita", start = 1 } },
        }, idempotent: true);
        var formId = createdForm.GetProperty("id").GetGuid();
        var formVersion = createdForm.GetProperty("version").GetUInt32();
        var q0Id = createdForm.GetProperty("questions")[0].GetProperty("fieldId").GetGuid();
        var q1Id = createdForm.GetProperty("questions")[1].GetProperty("fieldId").GetGuid();
        var c0Id = createdForm.GetProperty("questions")[1].GetProperty("options")[0].GetProperty("choiceId").GetGuid();
        var t0Id = createdForm.GetProperty("titles")[0].GetProperty("titleId").GetGuid();

        // Segundo formulario para probar choque de prefijo al editar y publicación incompleta.
        var emptyForm = await PostAsync("Segundo formulario con prefijo propuesto", FormsRoot, FormsRoot,
            new { name = "Control de flota", audience = "Employees", submitLabel = "Guardar" }, idempotent: true);
        var emptyFormId = emptyForm.GetProperty("id").GetGuid();

        await GetAsync("Listado de formularios", FormsRoot, FormsRoot + "?sort=-updatedAtUtc");
        await GetAsync("Listado de formularios con orden inválido", FormsRoot, FormsRoot + "?sort=unknown");
        await GetAsync("Resumen del listado de formularios", FormsRoot + "/filter-counts", FormsRoot + "/filter-counts");
        await GetAsync("Detalle de formulario", FormWithId, $"{FormsRoot}/{formId}");
        await GetAsync("Detalle de un formulario que no existe", FormWithId, $"{FormsRoot}/{Guid.NewGuid()}");

        var fortyOneQuestions = Enumerable.Range(1, 41)
            .Select(index => (object)new { type = "ShortText", label = $"P{index}", required = false })
            .ToArray();
        var twentyOneOptions = Enumerable.Range(1, 21)
            .Select(index => (object)new { label = $"Opción {index}" })
            .ToArray();

        await PostAsync("Alta de formulario sin nombre", FormsRoot, FormsRoot,
            new { name = "", audience = "Employees" }, idempotent: true);
        await PostAsync("Alta de formulario con prefijo inválido", FormsRoot, FormsRoot,
            new { name = "Pedido", prefix = "1PED", audience = "Customers" }, idempotent: true);
        await PostAsync("Alta de formulario con prefijo ocupado", FormsRoot, FormsRoot,
            new { name = "Otra visita", prefix = "VIS", audience = "Customers" }, idempotent: true);
        await PostAsync("Alta de formulario con pregunta inválida", FormsRoot, FormsRoot, new
        {
            name = "Pedido",
            audience = "Customers",
            questions = new object[] { new { fieldId = Guid.NewGuid(), type = "ShortText", label = "Notas", required = false } },
        }, idempotent: true);
        await PostAsync("Alta de formulario con catálogo no disponible", FormsRoot, FormsRoot, new
        {
            name = "Pedido",
            audience = "Customers",
            questions = new object[] { new { type = "Choice", label = "Proveedor", required = true, catalogId = Guid.NewGuid() } },
        }, idempotent: true);
        await PostAsync("Alta de formulario con más de 40 preguntas", FormsRoot, FormsRoot,
            new { name = "Largo", audience = "Employees", questions = fortyOneQuestions }, idempotent: true);
        await PostAsync("Alta de formulario con más de 20 opciones en elegir varias", FormsRoot, FormsRoot, new
        {
            name = "Opciones",
            audience = "Employees",
            questions = new object[]
            {
                new
                {
                    type = "MultiChoice",
                    label = "Ítems",
                    required = true,
                    minSelections = 1,
                    maxSelections = 5,
                    options = twentyOneOptions,
                },
            },
        }, idempotent: true);

        var updatedDraft = await PutDraftAsync("Guardar borrador de formulario", formId, FormDraftPath, new
        {
            name = "Visita a cliente",
            prefix = "VIS",
            audience = "Both",
            submitLabel = "Confirmar visita",
            questions = new object[]
            {
                new { fieldId = q0Id, type = "ShortText", label = "Cliente", required = true, maxLength = 80 },
                new { type = "Date", label = "Fecha de la visita", required = false },
                new
                {
                    fieldId = q1Id,
                    type = "MultiChoice",
                    label = "Fallas",
                    help = "Elegí hasta 2",
                    required = false,
                    minSelections = 0,
                    maxSelections = 2,
                    options = new object[]
                    {
                        new { choiceId = c0Id, label = "Frío" },
                        new { label = "Luz" },
                    },
                },
                new
                {
                    type = "Choice",
                    label = "Proveedor",
                    required = false,
                    catalogId = suppliersId,
                    presentation = new
                    {
                        title = new[] { "text" },
                        description = new[] { "field:" + zonaFieldId.ToString("D") },
                    },
                },
            },
            titles = new object[] { new { titleId = t0Id, text = "Resultado de la visita", start = 2 } },
            version = formVersion,
        });
        var nextVersion = updatedDraft.GetProperty("version").GetUInt32();

        await GetAsync("Detalle de catálogo usado por un formulario", WithId, $"{Root}/{suppliersId}");
        await GetAsync("Formularios que usan el catálogo", WithId + "/used-by", $"{Root}/{suppliersId}/used-by");
        await GetAsync("Formularios que usan el catálogo con orden inválido", WithId + "/used-by", $"{Root}/{suppliersId}/used-by?sort=status");
        await GetAsync("Formularios que usan un catálogo que no está", WithId + "/used-by", $"{Root}/{Guid.NewGuid()}/used-by");
        await PutAsync("Guardar quitando un campo que usa un formulario", suppliersId, new
        {
            name = "Proveedores",
            isActive = true,
            version = supplierVersion,
            fields = new object[]
            {
                new { id = cuitFieldId, key = cuitKey, name = "CUIT", type = "Text", required = true, unique = true },
                new { id = plazoFieldId, key = plazoKey, name = "Plazo de pago", type = "WholeNumber", required = false, unique = false },
            },
            presentation = new { title = new[] { "text" }, description = new[] { "detail" } },
        });

        await PutDraftAsync("Guardar borrador con datos inválidos", formId, FormDraftPath,
            new { name = "", prefix = "VIS", audience = "Both", questions = Array.Empty<object>(), version = nextVersion });
        await PutDraftAsync("Guardar borrador de un formulario que no existe", Guid.NewGuid(), FormDraftPath,
            new { name = "Visita", prefix = "VIS", audience = "Both", questions = Array.Empty<object>(), version = nextVersion });
        await PutDraftAsync("Guardar borrador con versión vieja", formId, FormDraftPath,
            new { name = "Visita", prefix = "VIS", audience = "Both", questions = Array.Empty<object>(), version = formVersion });
        await PutDraftAsync("Guardar borrador con prefijo inválido", formId, FormDraftPath,
            new { name = "Visita", prefix = "1VIS", audience = "Both", questions = Array.Empty<object>(), version = nextVersion });
        await PutDraftAsync("Guardar borrador con prefijo ocupado", formId, FormDraftPath,
            new { name = "Visita", prefix = "CON", audience = "Both", questions = Array.Empty<object>(), version = nextVersion });
        await PutDraftAsync("Guardar borrador con identidad de pregunta desconocida", formId, FormDraftPath, new
        {
            name = "Visita",
            prefix = "VIS",
            audience = "Both",
            questions = new object[] { new { fieldId = Guid.NewGuid(), type = "ShortText", label = "Otra", required = false } },
            version = nextVersion,
        });
        await PutDraftAsync("Guardar borrador con catálogo no disponible", formId, FormDraftPath, new
        {
            name = "Visita",
            prefix = "VIS",
            audience = "Both",
            questions = new object[] { new { type = "Choice", label = "Proveedor", required = true, catalogId = Guid.NewGuid() } },
            version = nextVersion,
        });
        await PutDraftAsync("Guardar borrador con más de 40 preguntas", formId, FormDraftPath,
            new { name = "Visita", prefix = "VIS", audience = "Both", questions = fortyOneQuestions, version = nextVersion });
        await PutDraftAsync("Guardar borrador con más de 20 opciones en elegir varias", formId, FormDraftPath, new
        {
            name = "Visita",
            prefix = "VIS",
            audience = "Both",
            questions = new object[]
            {
                new
                {
                    type = "MultiChoice",
                    label = "Ítems",
                    required = true,
                    minSelections = 1,
                    maxSelections = 5,
                    options = twentyOneOptions,
                },
            },
            version = nextVersion,
        });

        await RecordFormPublicationExamplesAsync(
            hostServices,
            channel,
            clock,
            formId,
            q0Id,
            emptyFormId,
            suppliersId,
            inactiveCatalogId,
            fullCatalogId);

        await PutDraftAsync("Guardar borrador cambiando un prefijo ya bloqueado", formId, FormDraftPath,
            new { name = "Visita", prefix = "OTRO", audience = "Both", questions = Array.Empty<object>(), version = nextVersion });
    }

    private async Task RecordFormPublicationExamplesAsync(
        IServiceProvider hostServices,
        FormPublicationsTests.FakeFormChannel channel,
        ControllableClock clock,
        Guid formId,
        Guid q0Id,
        Guid emptyFormId,
        Guid suppliersId,
        Guid inactiveCatalogId,
        Guid fullCatalogId)
    {
        const string FormsRoot = FormsTestData.Forms;
        const string FormWithId = FormsRoot + "/{id}";
        const string ChecksPath = FormWithId + "/publication-checks";
        const string PublicationsPath = FormWithId + "/publications";
        const string PublicationWithId = PublicationsPath + "/{publicationId}";
        const string CheckPubPath = PublicationWithId + "/check";
        const string ResolutionPath = PublicationWithId + "/resolution";
        const string DiscardPath = PublicationWithId + "/discard";

        var preCheck = await PostEmptyAsync(null, ChecksPath, $"{FormsRoot}/{formId}/publication-checks");
        var contentHash = preCheck.GetProperty("contentHash").GetString()!;
        _recorder.Replace(contentHash, "c7d462fd233a741a293f4c10a9e846650ecd53473cfde1686dc96277e4f44194");
        await PostEmptyAsync("Comprobar qué se publica", ChecksPath, $"{FormsRoot}/{formId}/publication-checks");
        await PostEmptyAsync("Comprobar publicación de un formulario que no existe", ChecksPath,
            $"{FormsRoot}/{Guid.NewGuid()}/publication-checks");

        await PostAsync("Publicar sin hash de contenido", PublicationsPath, $"{FormsRoot}/{formId}/publications",
            new { contentHash = "" }, idempotent: true);
        await PostAsync("Publicar un formulario que no existe", PublicationsPath, $"{FormsRoot}/{Guid.NewGuid()}/publications",
            new { contentHash }, idempotent: true);
        await PostAsync("Publicar con un hash viejo", PublicationsPath, $"{FormsRoot}/{formId}/publications",
            new { contentHash = new string('0', 64) }, idempotent: true);

        channel.ConnectedNumber = false;
        await PostAsync("Publicar sin número conectado", PublicationsPath, $"{FormsRoot}/{formId}/publications",
            new { contentHash }, idempotent: true);
        channel.ConnectedNumber = true;

        channel.NextCheck = _ => new StructuredFormCheck([
            new StructuredFormIssue(q0Id, null, null, "questions.0.label", "WhatsApp.Flow.LabelTooLong", 20, 25),
        ]);
        await PostAsync("Publicar con un problema del canal", PublicationsPath, $"{FormsRoot}/{formId}/publications",
            new { contentHash }, idempotent: true);
        channel.NextCheck = _ => StructuredFormCheck.Valid;

        channel.NextPublish = _ => new StructuredPublicationResult(
            StructuredPublicationState.Published,
            RequiresReview: false,
            FlowName: "Visita a cliente · v1 · ab63a1f9",
            ErrorCode: null,
            Issues: []);
        var accepted = await PostAsync("Iniciar publicación en WhatsApp", PublicationsPath, $"{FormsRoot}/{formId}/publications",
            new { contentHash }, idempotent: true);
        var pub1Id = accepted.GetProperty("publicationId").GetGuid();

        await PostAsync("Publicar mientras otra sigue en curso", PublicationsPath, $"{FormsRoot}/{formId}/publications",
            new { contentHash }, idempotent: true);

        await FormPublicationsTests.RunPublicationAsync(hostServices, pub1Id);

        await PostAsync("Publicar sin cambios nuevos", PublicationsPath, $"{FormsRoot}/{formId}/publications",
            new { contentHash }, idempotent: true);

        // Errores del borrador comprobados al iniciar la publicación.
        var emptyHash = (await PostEmptyAsync(null, ChecksPath, $"{FormsRoot}/{emptyFormId}/publication-checks"))
            .GetProperty("contentHash").GetString()!;
        await PostAsync("Publicar un formulario incompleto", PublicationsPath, $"{FormsRoot}/{emptyFormId}/publications",
            new { contentHash = emptyHash }, idempotent: true);

        var invalidPresentationForm = await CreateSilentFormAsync("Presentación inválida", new
        {
            type = "Choice",
            label = "Proveedor",
            required = true,
            catalogId = suppliersId,
            presentation = new { title = new[] { "field:" + Guid.NewGuid().ToString("D") }, description = Array.Empty<string>() },
        });
        var invalidPresentationHash = (await PostEmptyAsync(null, ChecksPath, $"{FormsRoot}/{invalidPresentationForm}/publication-checks"))
            .GetProperty("contentHash").GetString()!;
        await PostAsync("Publicar con presentación propia inválida", PublicationsPath, $"{FormsRoot}/{invalidPresentationForm}/publications",
            new { contentHash = invalidPresentationHash }, idempotent: true);

        var inactiveCatalogForm = await CreateSilentFormAsync("Catálogo dado de baja", new
        {
            type = "Choice",
            label = "Talle",
            required = true,
            catalogId = inactiveCatalogId,
        });
        var inactiveCatalogHash = (await PostEmptyAsync(null, ChecksPath, $"{FormsRoot}/{inactiveCatalogForm}/publication-checks"))
            .GetProperty("contentHash").GetString()!;
        await PostAsync("Publicar con un catálogo dado de baja", PublicationsPath, $"{FormsRoot}/{inactiveCatalogForm}/publications",
            new { contentHash = inactiveCatalogHash }, idempotent: true);

        var tooLargeCatalogForm = await CreateSilentFormAsync("Catálogo grande", new
        {
            type = "Choice",
            label = "Ítem",
            required = true,
            catalogId = fullCatalogId,
        });
        var tooLargeCatalogHash = (await PostEmptyAsync(null, ChecksPath, $"{FormsRoot}/{tooLargeCatalogForm}/publication-checks"))
            .GetProperty("contentHash").GetString()!;
        await PostAsync("Publicar con un catálogo que supera el tope", PublicationsPath, $"{FormsRoot}/{tooLargeCatalogForm}/publications",
            new { contentHash = tooLargeCatalogHash }, idempotent: true);

        var longTitleCatalog = await CreateSilentCatalogWithLongPresentationAsync();
        var invalidCatalogPresentationForm = await CreateSilentFormAsync("Catálogo con título largo", new
        {
            type = "Choice",
            label = "Opción",
            required = true,
            catalogId = longTitleCatalog,
        });
        var invalidCatalogPresentationHash = (await PostEmptyAsync(null, ChecksPath, $"{FormsRoot}/{invalidCatalogPresentationForm}/publication-checks"))
            .GetProperty("contentHash").GetString()!;
        await PostAsync("Publicar con una opción de catálogo que no entra", PublicationsPath, $"{FormsRoot}/{invalidCatalogPresentationForm}/publications",
            new { contentHash = invalidCatalogPresentationHash }, idempotent: true);

        // Lectura de publicación.
        await GetAsync("Leer estado de publicación", PublicationWithId, $"{FormsRoot}/{formId}/publications/{pub1Id}");
        await GetAsync("Leer publicación de un formulario que no existe", PublicationWithId,
            $"{FormsRoot}/{Guid.NewGuid()}/publications/{pub1Id}");
        await GetAsync("Leer una publicación que no existe", PublicationWithId,
            $"{FormsRoot}/{formId}/publications/{Guid.NewGuid()}");

        // Publicación sin confirmar -> consultar, fallo de resolución fuera de NeedsReview y descartar.
        channel.AccountWithoutFlow = true;
        channel.NextPublish = _ => new StructuredPublicationResult(
            StructuredPublicationState.Uncertain,
            RequiresReview: false,
            FlowName: "Visita a cliente · v2 · 11223344",
            ErrorCode: null,
            Issues: []);
        channel.NextGet = _ => new StructuredPublicationResult(
            StructuredPublicationState.Uncertain,
            RequiresReview: false,
            FlowName: "Visita a cliente · v2 · 11223344",
            ErrorCode: null,
            Issues: []);
        var pub2Id = await StartSilentPublicationAsync(formId, contentHash);
        await FormPublicationsTests.RunPublicationAsync(hostServices, pub2Id);

        var now = TimeProvider.System.GetUtcNow();
        clock.Freeze(new DateTimeOffset(now.Year, now.Month, now.Day, now.Hour, now.Minute, 15, TimeSpan.Zero));
        try
        {
            await PostEmptyAsync("Consultar publicación de un formulario que no existe", CheckPubPath,
                $"{FormsRoot}/{Guid.NewGuid()}/publications/{pub2Id}/check");
            await PostEmptyAsync("Consultar una publicación que no existe", CheckPubPath,
                $"{FormsRoot}/{formId}/publications/{Guid.NewGuid()}/check");
            await PostEmptyAsync("Consultar publicación sin confirmar", CheckPubPath,
                $"{FormsRoot}/{formId}/publications/{pub2Id}/check");

            await PostAsync("Resolver una publicación que no está en revisión", ResolutionPath,
                $"{FormsRoot}/{formId}/publications/{pub2Id}/resolution", new { outcome = "Published" });

            await PostEmptyAsync("Descartar publicación de un formulario que no existe", DiscardPath,
                $"{FormsRoot}/{Guid.NewGuid()}/publications/{pub2Id}/discard");
            await PostEmptyAsync("Descartar una publicación que no existe", DiscardPath,
                $"{FormsRoot}/{formId}/publications/{Guid.NewGuid()}/discard");
            await PostEmptyAsync("Descartar una publicación sin confirmar", DiscardPath,
                $"{FormsRoot}/{formId}/publications/{pub2Id}/discard");
            await PostEmptyAsync("Descartar una publicación ya cerrada", DiscardPath,
                $"{FormsRoot}/{formId}/publications/{pub2Id}/discard");

            // Publicación en NeedsReview -> tope por minuto en /check y resolución manual.
            channel.NextPublish = _ => new StructuredPublicationResult(
                StructuredPublicationState.Uncertain,
                RequiresReview: true,
                FlowName: "Visita a cliente · v3 · 55667788",
                ErrorCode: null,
                Issues: []);
            channel.NextGet = _ => new StructuredPublicationResult(
                StructuredPublicationState.Uncertain,
                RequiresReview: true,
                FlowName: "Visita a cliente · v3 · 55667788",
                ErrorCode: null,
                Issues: []);
            var pub3Id = await StartSilentPublicationAsync(formId, contentHash);
            await FormPublicationsTests.RunPublicationAsync(hostServices, pub3Id);

            // Ya consumió 1 de 3 llamadas en pub2Id; 2 llamadas más agotan la ventana y la 4ª graba el 429 con retryAfter=45 fijo.
            await PostEmptyAsync(null, CheckPubPath, $"{FormsRoot}/{formId}/publications/{pub3Id}/check");
            await PostEmptyAsync(null, CheckPubPath, $"{FormsRoot}/{formId}/publications/{pub3Id}/check");
            await PostEmptyAsync("Consultar publicación superando el tope por minuto", CheckPubPath,
                $"{FormsRoot}/{formId}/publications/{pub3Id}/check");

            await PostAsync("Resolver publicación sin indicar resultado", ResolutionPath,
                $"{FormsRoot}/{formId}/publications/{pub3Id}/resolution", new { });
            await PostAsync("Resolver publicación de un formulario que no existe", ResolutionPath,
                $"{FormsRoot}/{Guid.NewGuid()}/publications/{pub3Id}/resolution", new { outcome = "Published" });
            await PostAsync("Resolver una publicación que no existe", ResolutionPath,
                $"{FormsRoot}/{formId}/publications/{Guid.NewGuid()}/resolution", new { outcome = "Published" });
            await PostAsync("Confirmar manualmente que la publicación salió", ResolutionPath,
                $"{FormsRoot}/{formId}/publications/{pub3Id}/resolution", new { outcome = "Published" });
        }
        finally
        {
            clock.Unfreeze();
        }

        // Vista oficial del Flow (E14, B7): éxito, 404 de definición y de versión sin vista, 503 de Meta y 429 del tope por minuto.
        const string PreviewPath = FormWithId + "/versions/{versionId}/preview";
        JsonElement detailAfterPubs;
        using (var detailDoc = await _client.GetFromJsonAsync<JsonDocument>($"{FormsRoot}/{formId}", Ct))
            detailAfterPubs = detailDoc!.RootElement.Clone();
        var activeVersionId = detailAfterPubs.GetProperty("activeVersion").GetProperty("id").GetGuid();
        var catalogQuestionFieldId = detailAfterPubs.GetProperty("questions")[3].GetProperty("fieldId").GetGuid();
        _recorder.Replace(catalogQuestionFieldId.ToString("N"), "00000000000040008000000000000099");

        clock.Freeze(new DateTimeOffset(now.Year, now.Month, now.Day, now.Hour, now.Minute, 15, TimeSpan.Zero).AddMinutes(5));
        try
        {
            await GetAsync("Vista oficial de un formulario que no existe", PreviewPath,
                $"{FormsRoot}/{Guid.NewGuid()}/versions/{activeVersionId}/preview");
            await GetAsync("Vista oficial de una versión sin vista oficial", PreviewPath,
                $"{FormsRoot}/{formId}/versions/{Guid.NewGuid()}/preview");
            await GetAsync("Vista oficial de una versión publicada", PreviewPath,
                $"{FormsRoot}/{formId}/versions/{activeVersionId}/preview");

            channel.NextPreview = _ => Result.Failure<StructuredPreview>(WhatsAppErrors.FlowPreviewUnavailable);
            await GetAsync("Vista oficial cuando WhatsApp no responde", PreviewPath,
                $"{FormsRoot}/{formId}/versions/{activeVersionId}/preview");
            channel.NextPreview = null;

            using (var thirdCall = await _client.GetAsync($"{FormsRoot}/{formId}/versions/{activeVersionId}/preview", Ct))
                Assert.Equal(HttpStatusCode.OK, thirdCall.StatusCode);
            await GetAsync("Vista oficial superando el tope por minuto", PreviewPath,
                $"{FormsRoot}/{formId}/versions/{activeVersionId}/preview");
        }
        finally
        {
            clock.Unfreeze();
        }

        channel.AccountWithoutFlow = false;
    }

    private sealed class ControllableClock : TimeProvider
    {
        private DateTimeOffset? _frozenUtc;
        private long _offset;
        private long _stride;

        public void Freeze(DateTimeOffset instantUtc) => _frozenUtc = instantUtc;

        public void Unfreeze() => _frozenUtc = null;

        /// <summary>Cada lectura del cronómetro avanza <paramref name="perRead"/>: lo que mide una duración la ve pasada de su plazo.</summary>
        public void Stall(TimeSpan perRead) => Interlocked.Exchange(ref _stride, (long)(perRead.TotalSeconds * TimestampFrequency));

        public void Resume() => Interlocked.Exchange(ref _stride, 0);

        public override DateTimeOffset GetUtcNow() => _frozenUtc ?? System.GetUtcNow();

        public override long GetTimestamp() => base.GetTimestamp() + Interlocked.Add(ref _offset, Interlocked.Read(ref _stride));
    }

    private async Task<Guid> CreateSilentFormAsync(string name, object question)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, FormsTestData.Forms)
        {
            Content = JsonContent.Create(new { name, audience = "Employees", submitLabel = "Enviar", questions = new[] { question } }),
        };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
        using var response = await _client.SendAsync(request, Ct);
        Assert.True(response.StatusCode == HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        return document.RootElement.GetProperty("id").GetGuid();
    }

    private async Task<Guid> CreateSilentCatalogWithLongPresentationAsync()
    {
        using var createRequest = new HttpRequestMessage(HttpMethod.Post, Root)
        {
            Content = JsonContent.Create(new
            {
                name = "Códigos largos",
                source = "Manual",
                items = new[] { new { localId = "n1", code = "CODIGO-LARGO-001", text = "Texto de veinte car.", isActive = true } },
            }),
        };
        createRequest.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
        using var createResponse = await _client.SendAsync(createRequest, Ct);
        Assert.True(createResponse.StatusCode == HttpStatusCode.Created, await createResponse.Content.ReadAsStringAsync(Ct));
        using var createdDoc = JsonDocument.Parse(await createResponse.Content.ReadAsStringAsync(Ct));
        var id = createdDoc.RootElement.GetProperty("catalog").GetProperty("id").GetGuid();
        var version = createdDoc.RootElement.GetProperty("catalog").GetProperty("version").GetUInt32();

        await PutAsync(null, id, new
        {
            name = "Códigos largos",
            isActive = true,
            version,
            presentation = new { title = new[] { "code", "text" }, description = Array.Empty<string>() },
        });
        return id;
    }

    private async Task<Guid> StartSilentPublicationAsync(Guid formId, string contentHash)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{FormsTestData.Forms}/{formId}/publications")
        {
            Content = JsonContent.Create(new { contentHash }),
        };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
        using var response = await _client.SendAsync(request, Ct);
        Assert.True(response.StatusCode == HttpStatusCode.Accepted, await response.Content.ReadAsStringAsync(Ct));
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        return document.RootElement.GetProperty("publicationId").GetGuid();
    }

    private async Task<JsonElement> PostEmptyAsync(string? name, string path, string url)
    {
        using var response = await _client.PostAsync(url, content: null, Ct);
        if (name is not null) return await _recorder.RecordAsync(name, "POST", path, response, Ct);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        return document.RootElement.Clone();
    }

    private async Task<JsonElement> PutDraftAsync(string name, Guid formId, string path, object body)
    {
        using var response = await _client.PutAsJsonAsync($"{FormsTestData.Forms}/{formId}/draft", body, Ct);
        return await _recorder.RecordAsync(name, "PUT", path, response, Ct);
    }

    private static object Item(string code, string text) => new { localId = "n" + code, code, text, isActive = true };

    private static ManualRequest Manual(params (string Code, string Text)[] items) =>
        new("Catálogo", "Manual", [.. items.Select((item, index) => new ManualItem($"n{index}", item.Code, item.Text, true))]);

    private sealed record ManualRequest(string Name, string Source, ManualItem[] Items);

    private sealed record ManualItem(string LocalId, string Code, string Text, bool IsActive);

    private static byte[] Csv(params string[] rows) => Encoding.UTF8.GetBytes(string.Join("\r\n", rows) + "\r\n");

    private async Task<JsonElement> GetAsync(string name, string path, string url)
    {
        using var response = await _client.GetAsync(url, Ct);
        return await _recorder.RecordAsync(name, "GET", path, response, Ct);
    }

    private async Task<JsonElement> PostAsync(string name, string path, string url, object body, bool idempotent = false)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(body) };
        if (idempotent) request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
        using var response = await _client.SendAsync(request, Ct);
        return await _recorder.RecordAsync(name, "POST", path, response, Ct);
    }

    /// <summary>Un guardado; sin nombre, prepara la corrida y no se graba.</summary>
    private async Task<JsonElement> PutAsync(string? name, Guid catalogId, object body)
    {
        using var response = await _client.PutAsJsonAsync($"{Root}/{catalogId}", body, Ct);
        if (name is not null) return await _recorder.RecordAsync(name, "PUT", WithId, response, Ct);
        Assert.True(response.StatusCode == HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        return document.RootElement.Clone();
    }

    private async Task<JsonElement> PreviewAsync(string? name, Guid catalogId, byte[] file, string? mode, uint version,
        string fileName = "pasted-rows.csv")
    {
        using var form = Form(file, fileName, mode, version);
        using var response = await _client.PostAsync($"{Root}/{catalogId}/imports/previews", form, Ct);
        if (name is not null) return await _recorder.RecordAsync(name, "POST", WithId + "/imports/previews", response, Ct);
        Assert.True(response.StatusCode == HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        return document.RootElement.Clone();
    }

    private async Task ApplyAsync(string name, Guid catalogId, byte[] file, string mode, string? sha256, uint version,
        string fileName = "pasted-rows.csv")
    {
        using var form = Form(file, fileName, mode, version);
        if (sha256 is not null) form.Add(new StringContent(sha256), "sha256");
        form.Add(new StringContent("false"), "skipErrorRows");
        form.Add(new StringContent("0"), "confirmedDeactivations");
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{Root}/{catalogId}/imports") { Content = form };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
        using var response = await _client.SendAsync(request, Ct);
        await _recorder.RecordAsync(name, "POST", WithId + "/imports", response, Ct);
    }

    private static MultipartFormDataContent Form(byte[] file, string fileName, string? mode, uint version)
    {
        var form = new MultipartFormDataContent { { new ByteArrayContent(file), "file", fileName } };
        if (mode is not null) form.Add(new StringContent(mode), "mode");
        form.Add(new StringContent(version.ToString(System.Globalization.CultureInfo.InvariantCulture)), "version");
        return form;
    }

    private async Task<IAsyncDisposable> TakeAsync(Guid tenantId, Guid userId, FormWorkLeaseKind kind)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        var taken = await scope.ServiceProvider.GetRequiredService<IFormWorkLease>().TryTakeAsync(userId, kind, Ct);
        Assert.True(taken.IsSuccess, taken.IsFailure ? taken.Error.Code : null);
        return taken.Value;
    }
}

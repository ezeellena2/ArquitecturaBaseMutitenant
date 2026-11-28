using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

/// <summary>
/// Los permisos de cada ruta de los catálogos, como los fija la tabla de rutas de la spec (§5 de la E12): sin sesión, 401; con
/// Formularios apagado, 404; un miembro sin permisos recibe 403 en todas, y uno con solo <c>formcatalogs.read</c>, en las que piden
/// <c>formcatalogs.manage</c>. La tabla tiene que nombrar cada ruta del controller, así una ruta nueva entra con su permiso. Lo que
/// suman los campos (E13) a esas rutas: el filtro <c>ids</c> de las opciones, paginado, hasta 100 y sin vacíos, y un código propio
/// para cada 409 del guardado (lección 2).
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class FormCatalogPermissionTests(ApiFactory factory)
{
    private const string Read = Permissions.Forms.CatalogsRead;
    private const string Manage = Permissions.Forms.CatalogsManage;

    private static readonly (string Method, string Route, string Permission)[] Routes =
    [
        ("GET", "", Read),
        ("GET", "/filter-counts", Read),
        ("POST", "", Manage),
        ("GET", "/{id:guid}", Read),
        ("PUT", "/{id:guid}", Manage),
        ("GET", "/{id:guid}/items", Read),
        ("POST", "/{id:guid}/imports/previews", Manage),
        ("POST", "/{id:guid}/imports", Manage),
        ("GET", "/{id:guid}/export", Read),
        ("GET", "/template", Read),
        ("GET", "/sources/members", Manage),
        ("GET", "/sources/members/roles", Manage),
        ("GET", "/sources/members/companies", Manage),
        ("GET", "/sources/contacts/tags", Manage),
        ("GET", "/sample-members", Read),
        ("GET", "/sample-contacts", Read),
        ("POST", "/previews", Read),
    ];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Each_route_answers_403_without_its_permission()
    {
        var actual = factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Select(endpoint => (Path: "/" + (endpoint.RoutePattern.RawText ?? string.Empty).Trim('/'), Endpoint: endpoint))
            .Where(route => route.Path.StartsWith(FormsTestData.Catalogs, StringComparison.Ordinal))
            .SelectMany(route => route.Endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()!.HttpMethods
                .Select(method => $"{method} {route.Path}"))
            .Order(StringComparer.Ordinal);
        Assert.Equal(Routes.Select(route => $"{route.Method} {FormsTestData.Catalogs}{route.Route}").Order(StringComparer.Ordinal), actual);

        var (_, tenantId, _) = await FormsTestData.BusinessAsync(factory, "Permisos de catálogos");
        var catalog = await FormsTestData.CreateManualAsync(factory, tenantId, "Permisos", ("A", "Uno"));
        using var without = await FormsTestData.MemberAsync(factory, tenantId, permission: null);
        using var reader = await FormsTestData.MemberAsync(factory, tenantId, Read);
        using var anonymous = FormsTestData.Client(factory);
        // El dueño de una organización sin Formularios: tiene todos los permisos, y el módulo apagado lo esconde antes.
        using var off = FormsTestData.Client(factory);
        var offOwner = await AccountJourney.RegisterAsync(factory, off, Ct);
        await AccountJourney.AuthorizeAsync(off, "business", Ct,
            await OrganizationJourney.StageAsync(factory, offOwner, "Sin Formularios " + Guid.NewGuid().ToString("N")[..8], Ct));

        foreach (var (method, route, permission) in Routes)
        {
            var path = FormsTestData.Catalogs + route.Replace("{id:guid}", catalog.Id.ToString("D"), StringComparison.Ordinal);
            using (var unauthenticated = await SendAsync(anonymous, method, path))
                Assert.True(unauthenticated.StatusCode == HttpStatusCode.Unauthorized, $"{method} {path} sin sesión: {(int)unauthenticated.StatusCode}");
            using (var hidden = await SendAsync(off, method, path))
                Assert.True(hidden.StatusCode == HttpStatusCode.NotFound, $"{method} {path} con Formularios apagado: {(int)hidden.StatusCode}");
            using (var denied = await SendAsync(without, method, path))
                Assert.True(denied.StatusCode == HttpStatusCode.Forbidden, $"{method} {path} sin permisos: {(int)denied.StatusCode}");
            using var read = await SendAsync(reader, method, path);
            if (permission == Manage)
                Assert.True(read.StatusCode == HttpStatusCode.Forbidden, $"{method} {path} solo con {Read}: {(int)read.StatusCode}");
            else
                Assert.True(read.StatusCode != HttpStatusCode.Forbidden, $"{method} {path} con {Read}: 403");
        }
    }

    /// <summary>
    /// <c>ids</c> (E13) trae solo las opciones que nombra, de este catálogo, en su orden y paginadas; más de 100, una vacía o la
    /// identidad nula dan 400 en <c>ids</c>.
    /// </summary>
    [Fact]
    public async Task Items_named_by_ids_come_paged_and_more_than_100_or_an_empty_one_is_400()
    {
        var (client, tenantId, _) = await FormsTestData.BusinessAsync(factory, "Opciones por identidad");
        using var owner = client;
        var catalog = await FormsTestData.CreateManualAsync(factory, tenantId, "Muchas",
            [.. Enumerable.Range(1, 13).Select(index => ($"C{index}", $"Opción {index}"))]);
        var other = await FormsTestData.CreateManualAsync(factory, tenantId, "Otra", ("X", "De otro catálogo"));
        var path = $"{FormsTestData.Catalogs}/{catalog.Id:D}/items";
        var saved = await ItemsAsync(owner, path + "?pageSize=20");
        var elsewhere = (await ItemsAsync(owner, $"{FormsTestData.Catalogs}/{other.Id:D}/items")).Items.Single().Id;
        // Las doce últimas, en desorden, y una opción de otro catálogo, que no viene.
        var named = string.Concat(saved.Items.Skip(1).Reverse().Select(item => item.Id).Append(elsewhere).Select(id => $"&ids={id:D}"));

        var first = await ItemsAsync(owner, $"{path}?pageSize=10{named}");
        var second = await ItemsAsync(owner, $"{path}?pageSize=10&page=2{named}");
        Assert.Equal((12, 2), (first.TotalCount, first.TotalPages));
        Assert.Equal(saved.Items.Skip(1).Select(item => item.Code), first.Items.Concat(second.Items).Select(item => item.Code));

        var tooMany = string.Concat(Enumerable.Range(0, FormCatalogLimits.MaxItemIds + 1).Select(_ => $"&ids={Guid.NewGuid():D}"));
        // Más de 100 o la identidad nula los rechaza el validador, en ids; uno vacío no es una identidad y lo rechaza el binding,
        // como cualquier parámetro que no se puede leer.
        foreach (var (name, query, code) in new[]
                 {
                     ("101 ids", tooMany, "Validation.Failed"), ("id nulo", $"&ids={Guid.Empty:D}", "Validation.Failed"), ("ids vacío", "&ids=", "Request.Invalid"),
                 })
        {
            using var invalid = await owner.GetAsync($"{path}?pageSize=10{query}", Ct);
            var body = await invalid.Content.ReadAsStringAsync(Ct);
            Assert.True(invalid.StatusCode == HttpStatusCode.BadRequest, $"{name}: {(int)invalid.StatusCode} {body}");
            using var problem = JsonDocument.Parse(body);
            Assert.True(problem.RootElement.GetProperty("code").GetString() == code, $"{name}: {body}");
            if (code == "Validation.Failed")
                Assert.True(problem.RootElement.GetProperty("errors").EnumerateObject()
                    .Any(error => error.Name.StartsWith("ids", StringComparison.OrdinalIgnoreCase)), $"{name}: {body}");
        }
    }

    /// <summary>
    /// Un código por cada 409 del guardado (lección 2): la versión vieja es <c>General.ConcurrencyConflict</c>, el único que pone el
    /// editor en conflicto, y dar de baja un catálogo que es la fuente de un campo activo es <c>Forms.Catalog.SourceInUse</c>, un
    /// error que se corrige: no cambia nada y la misma versión se sigue guardando.
    /// </summary>
    [Fact]
    public async Task Each_409_of_a_save_has_its_own_code_and_a_source_in_use_keeps_the_version()
    {
        var (client, tenantId, _) = await FormsTestData.BusinessAsync(factory, "Un código por cada 409");
        using var owner = client;
        var zones = await FormsTestData.CreateManualAsync(factory, tenantId, "Zonas", ("N", "Norte"));
        using (var create = new HttpRequestMessage(HttpMethod.Post, FormsTestData.Catalogs)
        {
            Content = JsonContent.Create(new
            {
                name = "Clientes",
                source = "Manual",
                fields = new[] { new { localId = "zona", name = "Zona", type = "Catalog", sourceCatalogId = zones.Id, required = false, unique = false } },
            }),
        })
        {
            create.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
            using var created = await owner.SendAsync(create, Ct);
            Assert.True(created.StatusCode == HttpStatusCode.Created, await created.Content.ReadAsStringAsync(Ct));
        }
        var path = $"{FormsTestData.Catalogs}/{zones.Id:D}";
        object Save(uint version, bool isActive = true) => new { name = "Zonas", isActive, version };
        uint current;
        using (var renamed = await owner.PutAsJsonAsync(path, new { name = "Zonas", description = "Las del reparto", isActive = true, version = zones.Version }, Ct))
        {
            Assert.True(renamed.StatusCode == HttpStatusCode.OK, await renamed.Content.ReadAsStringAsync(Ct));
            using var body = JsonDocument.Parse(await renamed.Content.ReadAsStringAsync(Ct));
            current = body.RootElement.GetProperty("version").GetUInt32();
        }

        using (var stale = await owner.PutAsJsonAsync(path, Save(zones.Version), Ct))
            Assert.Equal((HttpStatusCode.Conflict, "General.ConcurrencyConflict"), await CodeAsync(stale));
        using (var inUse = await owner.PutAsJsonAsync(path, Save(current, isActive: false), Ct))
            Assert.Equal((HttpStatusCode.Conflict, FormCatalogErrors.SourceInUseCode), await CodeAsync(inUse));
        using (var detail = await owner.GetFromJsonAsync<JsonDocument>(path, Ct))
            Assert.Equal((true, current), (detail!.RootElement.GetProperty("isActive").GetBoolean(), detail.RootElement.GetProperty("version").GetUInt32()));
        using var corrected = await owner.PutAsJsonAsync(path, Save(current), Ct);
        Assert.True(corrected.StatusCode == HttpStatusCode.OK, await corrected.Content.ReadAsStringAsync(Ct));
    }

    private static async Task<(HttpStatusCode Status, string? Code)> CodeAsync(HttpResponseMessage response)
    {
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        return (response.StatusCode, problem.RootElement.GetProperty("code").GetString());
    }

    private static async Task<ItemsPage> ItemsAsync(HttpClient client, string url)
    {
        using var response = await client.GetAsync(url, Ct);
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"{url}: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync(Ct)}");
        return (await response.Content.ReadFromJsonAsync<ItemsPage>(Ct))!;
    }

    private sealed record ItemsPage(ItemRow[] Items, int TotalCount, int TotalPages);

    private sealed record ItemRow(Guid Id, string Code);

    // Cada pedido con un cuerpo vacío del tipo que acepta la ruta (las importaciones, multipart: con otro, el ruteo responde 415
    // antes de mirar el permiso) y su clave de idempotencia: el permiso se mira antes que el cuerpo.
    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, string method, string path)
    {
        using var request = new HttpRequestMessage(new HttpMethod(method), path);
        if (method != "GET")
        {
            request.Content = path.Contains("/imports", StringComparison.Ordinal)
                ? new MultipartFormDataContent { { new StringContent("Replace"), "mode" } }
                : JsonContent.Create(new { });
            request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
        }
        return await client.SendAsync(request, Ct);
    }
}

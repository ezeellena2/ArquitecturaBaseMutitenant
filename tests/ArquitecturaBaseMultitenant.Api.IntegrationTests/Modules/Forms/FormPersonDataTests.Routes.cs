using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

/// <summary>
/// E16 · B12: cada ruta de los datos de las personas, como la fija el contrato del plan. Sin sesión, 401; con Formularios apagado,
/// 404; sin todos sus permisos, 403 (la tabla de valores pide <c>formpersondata.manage</c> y <c>users.read</c>, y con uno solo no
/// alcanza), y con ellos, la respuesta; un pedido mal formado, 400; una versión vieja, 409; una página fuera de rango, vacía y con
/// su total. La tabla nombra cada ruta del controller, así una ruta nueva entra con sus permisos.
/// </summary>
public sealed partial class FormPersonDataTests
{
    private const string PersonDataRoot = FormsTestData.Forms + "/person-data";
    private const string DataManage = Permissions.Forms.PersonDataManage;

    /// <summary>La ruta, los permisos que pide (todos), si pagina y un pedido mal formado (lo que se suma a la dirección de un GET, o un cuerpo).</summary>
    private static readonly (string Method, string Route, string[] Permissions, bool Paged, object? Invalid)[] PersonDataRoutes =
    [
        ("GET", "", [DataManage], true, "?pageSize=7"),
        ("POST", "", [DataManage], false, new { type = "Text" }),
        ("PUT", "/{id}", [DataManage], false, new { name = "Zona", type = "Catalog" }),
        ("GET", "/catalogs", [DataManage], true, "?pageSize=7"),
        ("GET", "/values", [DataManage, Permissions.Users.Read], true, "?pageSize=7"),
        ("GET", "/options", [Permissions.Forms.Manage], true, "?pageSize=7"),
        ("GET", "/{id}/options", [Permissions.Users.Manage], true, "?pageSize=7"),
        ("GET", "/members/{memberId}", [Permissions.Users.Manage], false, null),
        ("PUT", "/members/{memberId}", [Permissions.Users.Manage], false, new { version = 1 }),
    ];

    [Fact]
    public async Task Each_route_answers_401_404_off_403_without_all_its_permissions_400_409_and_out_of_range_pages()
    {
        var actual = factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Select(endpoint => (Path: "/" + (endpoint.RoutePattern.RawText ?? string.Empty).Trim('/'), Endpoint: endpoint))
            .Where(route => route.Path == PersonDataRoot || route.Path.StartsWith(PersonDataRoot + "/", StringComparison.Ordinal))
            .SelectMany(route => route.Endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()!.HttpMethods
                .Select(method => $"{method} {route.Path.Replace(":guid", "", StringComparison.Ordinal).Replace("memberid", "memberId", StringComparison.Ordinal)}"))
            .Order(StringComparer.Ordinal);
        Assert.Equal(PersonDataRoutes.Select(route => $"{route.Method} {PersonDataRoot}{route.Route}").Order(StringComparer.Ordinal), actual);

        var (owner, tenantId, _) = await FormsTestData.BusinessAsync(factory, "Rutas de los datos");
        using var client = owner;
        var zones = await FormsTestData.CreateManualAsync(factory, tenantId, "Zonas", ("N", "Norte"), ("S", "Sur"));
        var north = (await OptionIdsAsync(tenantId, zones.Id))["N"];
        var zoneId = (await CreateAsync(client, new { name = "Zona", type = "Catalog", catalogId = zones.Id })).GetProperty("id").GetGuid();
        var memberId = await OrganizationJourney.AddNamedMemberAsync(factory, tenantId, "Ana Rutas", Ct);

        // Cada cliente con los permisos que le da su rol, con lo que incluyen (users.manage incluye users.read).
        var clients = new List<(string Who, HttpClient Client, string[] Granted)>
        {
            ("sin permisos", await FormsTestData.MemberAsync(factory, tenantId, permission: null), []),
            ($"solo con {DataManage}", await FormsTestData.MemberAsync(factory, tenantId, DataManage), [DataManage]),
            ($"solo con {Permissions.Users.Read}", await FormsTestData.MemberAsync(factory, tenantId, Permissions.Users.Read), [Permissions.Users.Read]),
            ($"con {DataManage} y {Permissions.Users.Read}", await FormsTestData.MemberAsync(factory, tenantId, DataManage, Permissions.Users.Read),
                [DataManage, Permissions.Users.Read]),
            ($"solo con {Permissions.Forms.Manage}", await FormsTestData.MemberAsync(factory, tenantId, Permissions.Forms.Manage),
                [Permissions.Forms.Manage, Permissions.Forms.Read]),
            ($"solo con {Permissions.Users.Manage}", await FormsTestData.MemberAsync(factory, tenantId, Permissions.Users.Manage),
                [Permissions.Users.Manage, Permissions.Users.Read]),
        };
        using var anonymous = FormsTestData.Client(factory);
        // El dueño de una organización sin Formularios: tiene todos los permisos, y el módulo apagado lo esconde antes.
        using var off = FormsTestData.Client(factory);
        var offOwner = await AccountJourney.RegisterAsync(factory, off, Ct);
        await AccountJourney.AuthorizeAsync(off, "business", Ct,
            await OrganizationJourney.StageAsync(factory, offOwner, "Sin datos " + Guid.NewGuid().ToString("N")[..8], Ct));
        try
        {
            foreach (var (method, route, permissions, paged, invalid) in PersonDataRoutes)
            {
                var path = PersonDataRoot + route.Replace("{id}", zoneId.ToString("D"), StringComparison.Ordinal)
                    .Replace("{memberId}", memberId.ToString("D"), StringComparison.Ordinal);
                var name = $"{method} {route}";
                var success = method == "POST" ? HttpStatusCode.Created : HttpStatusCode.OK;
                await ExpectAsync(anonymous, HttpStatusCode.Unauthorized, "sin sesión");
                await ExpectAsync(off, HttpStatusCode.NotFound, "con Formularios apagado");
                foreach (var (who, member, granted) in clients)
                    await ExpectAsync(member, permissions.All(permission => granted.Contains(permission)) ? success : HttpStatusCode.Forbidden, who);
                await ExpectAsync(client, success, "el dueño");

                if (invalid is not null)
                {
                    using var rejected = await SendPersonDataAsync(client, method, invalid is string query ? path + query : path,
                        invalid is string ? null : invalid);
                    var problem = await rejected.Content.ReadAsStringAsync(Ct);
                    Assert.True(rejected.StatusCode == HttpStatusCode.BadRequest, $"{name} mal formado: {(int)rejected.StatusCode} {problem}");
                    using var document = JsonDocument.Parse(problem);
                    Assert.Equal("Validation.Failed", document.RootElement.GetProperty("code").GetString());
                }

                if (paged)
                {
                    // Una página fuera de rango llega vacía, con el total real.
                    using var response = await client.GetAsync(path + "?page=99", Ct);
                    var text = await response.Content.ReadAsStringAsync(Ct);
                    Assert.True(response.StatusCode == HttpStatusCode.OK, $"{name} página 99: {(int)response.StatusCode} {text}");
                    using var page = JsonDocument.Parse(text);
                    Assert.Empty(page.RootElement.GetProperty("items").EnumerateArray());
                    Assert.True(page.RootElement.GetProperty("totalCount").GetInt32() > 0, $"{name} perdió su total: {text}");
                }

                async Task ExpectAsync(HttpClient who, HttpStatusCode expected, string label)
                {
                    using var response = await SendPersonDataAsync(who, method, path, await BodyAsync(route));
                    Assert.True(response.StatusCode == expected,
                        $"{name} {label}: {(int)response.StatusCode}, se esperaba {(int)expected} {await response.Content.ReadAsStringAsync(Ct)}");
                }
            }

            // Una versión vieja es una edición simultánea, del dato y de los valores de la persona.
            var data = await RowAsync(client, zoneId);
            await ExpectConflictAsync($"{PersonDataRoot}/{zoneId:D}", new
            {
                name = "Zona",
                type = "Catalog",
                catalogId = zones.Id,
                isActive = true,
                version = data.GetProperty("version").GetUInt32() + 1,
            });
            var values = await client.GetFromJsonAsync<JsonElement>($"{PersonDataRoot}/members/{memberId:D}", Ct);
            await ExpectConflictAsync($"{PersonDataRoot}/members/{memberId:D}", new
            {
                values = new Dictionary<Guid, string?> { [zoneId] = north.ToString("D") },
                version = values.GetProperty("version").GetUInt32() + 1,
            });
        }
        finally
        {
            foreach (var (_, member, _) in clients) member.Dispose();
        }

        // Un cuerpo válido con lo de ahora: un nombre nuevo al crear y la versión recién leída al guardar.
        async Task<object?> BodyAsync(string route) => route switch
        {
            "" => new { name = "Dato " + Guid.NewGuid().ToString("N")[..8], type = "Text" },
            "/{id}" => new
            {
                name = "Zona",
                type = "Catalog",
                catalogId = zones.Id,
                isActive = true,
                version = (await RowAsync(client, zoneId)).GetProperty("version").GetUInt32(),
            },
            "/members/{memberId}" => new
            {
                values = new Dictionary<Guid, string?> { [zoneId] = north.ToString("D") },
                version = (await client.GetFromJsonAsync<JsonElement>($"{PersonDataRoot}/members/{memberId:D}", Ct)).GetProperty("version")
                    is { ValueKind: JsonValueKind.Number } version ? version.GetUInt32() : (uint?)null,
            },
            _ => null,
        };

        async Task ExpectConflictAsync(string path, object body)
        {
            using var response = await client.PutAsJsonAsync(path, body, Ct);
            var text = await response.Content.ReadAsStringAsync(Ct);
            Assert.True(response.StatusCode == HttpStatusCode.Conflict, $"PUT {path} con una versión vieja: {(int)response.StatusCode} {text}");
            using var document = JsonDocument.Parse(text);
            Assert.Equal("General.ConcurrencyConflict", document.RootElement.GetProperty("code").GetString());
        }
    }

    private static async Task<JsonElement> CreateAsync(HttpClient client, object body)
    {
        using var response = await SendPersonDataAsync(client, "POST", PersonDataRoot, body);
        var text = await response.Content.ReadAsStringAsync(Ct);
        Assert.True(response.StatusCode == HttpStatusCode.Created, $"POST {PersonDataRoot}: {(int)response.StatusCode} {text}");
        using var document = JsonDocument.Parse(text);
        return document.RootElement.Clone();
    }

    private static async Task<JsonElement> RowAsync(HttpClient client, Guid id)
    {
        var page = await client.GetFromJsonAsync<JsonElement>($"{PersonDataRoot}?pageSize=100", Ct);
        return page.GetProperty("items").EnumerateArray().Single(row => row.GetProperty("id").GetGuid() == id);
    }

    private static async Task<HttpResponseMessage> SendPersonDataAsync(HttpClient client, string method, string path, object? body)
    {
        using var request = new HttpRequestMessage(new HttpMethod(method), path);
        if (method != "GET") request.Content = JsonContent.Create(body ?? new { });
        if (method == "POST") request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
        return await client.SendAsync(request, Ct);
    }
}

using System.Net;
using System.Net.Http.Json;
using System.Reflection;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Api.Modules.Forms.Contracts;
using ArquitecturaBaseMultitenant.Api.Modules.Forms.Controllers;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

/// <summary>
/// E15 · B11: cada ruta de las respuestas, como la fija el contrato del plan. Sin sesión, 401; con Formularios apagado, 404; sin su
/// permiso, 403 antes de mirar el formulario, y con él, la respuesta; un pedido mal formado, 400; una página fuera de rango, vacía y
/// con su total. Los filtros privados viajan solo en el cuerpo, y el Excel va adjunto, con su nombre en UTF-8, sin guardarse en el
/// navegador ni adivinar su tipo. La tabla nombra cada ruta del controller, así una ruta nueva entra con su permiso.
/// </summary>
public sealed partial class FormRecordsTests
{
    private const string RecordsRead = Permissions.Forms.RecordsRead;
    private const string RecordsExport = Permissions.Forms.RecordsExport;
    private const string WorkflowPdfPath = "/{id}/records/{recordId}/pdf";

    private static readonly string TooLongSearch = new('b', 101);

    /// <summary>La ruta, su permiso, un pedido válido y uno mal formado (un cuerpo, o lo que se suma a la dirección de un GET).</summary>
    private static readonly (string Method, string Route, string Permission, object? Body, object? Invalid)[] Routes =
    [
        ("GET", "/overview", RecordsRead, null, "?pageSize=7"),
        ("GET", "/{id}/records/columns", RecordsRead, null, null),
        ("POST", "/{id}/records/search", RecordsRead, new { }, new { pageSize = 7 }),
        ("POST", "/{id}/records/facets", RecordsRead, new { dimensions = new[] { "company" } }, new { filters = new { search = TooLongSearch } }),
        ("POST", "/{id}/records/facet-options", RecordsRead, new { dimension = "company" }, new { dimension = "company", pageSize = 7 }),
        ("GET", "/{id}/records/{recordId}", RecordsRead, null, null),
        ("GET", "/{id}/records/{recordId}/workflow", RecordsRead, null, "?deliveryLimit=0"),
        ("GET", WorkflowPdfPath, RecordsRead, null, "?documentId=inválido"),
        ("GET", "/{id}/records/{recordId}/history", RecordsRead, null, "?pageSize=7"),
        ("GET", "/{id}/records/{recordId}/files/{fileId}/thumbnail", RecordsRead, null, null),
        ("GET", "/{id}/records/{recordId}/files/{fileId}/content", RecordsRead, null, null),
        ("POST", "/{id}/records/{recordId}/navigation", RecordsRead, new { }, new { filters = new { search = TooLongSearch } }),
        ("POST", "/{id}/records/export", RecordsExport, new { }, new { columns = "Visible" }),
        ("POST", "/{id}/records/dashboard", RecordsRead, new { }, new { filters = new { versions = new[] { 0 } } }),
        ("GET", "/{id}/dashboard-settings", RecordsRead, null, null),
        ("PUT", "/{id}/dashboard-settings", RecordsRead, new { hiddenCards = Array.Empty<string>(), countBy = new { } }, new { }),
    ];

    [Fact]
    public void The_private_filters_travel_only_in_the_body_of_each_route()
    {
        var actions = typeof(BusinessFormRecordsController).GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);
        Assert.NotEmpty(actions);
        foreach (var action in actions)
        {
            var parameters = action.GetParameters().Where(parameter => parameter.ParameterType != typeof(CancellationToken)).ToArray();
            Assert.All(parameters, parameter => Assert.True(parameter.IsDefined(typeof(FromRouteAttribute))
                || parameter.IsDefined(typeof(FromBodyAttribute)) || IsDocumentOrPageQuery(action.Name, parameter),
                $"{action.Name}.{parameter.Name} tiene un origen no previsto"));
            Assert.True(action.IsDefined(typeof(HttpGetAttribute)) || parameters.Count(parameter => parameter.IsDefined(typeof(FromBodyAttribute))) == 1,
                $"{action.Name} no lleva su cuerpo");
        }

        static bool IsDocumentOrPageQuery(string action, ParameterInfo parameter) =>
            parameter.IsDefined(typeof(FromQueryAttribute)) && ((action, parameter.Name) switch
            {
                (nameof(BusinessFormRecordsController.GetWorkflow), "deliveryAfter" or "deliveryLimit") => true,
                (nameof(BusinessFormRecordsController.GetPdf), "documentId") => true,
                (nameof(BusinessFormRecordsController.GetHistory), "query") => parameter.ParameterType == typeof(FormWorkflowPageHttpQuery),
                _ => false,
            });
    }

    [Fact]
    public async Task Each_route_answers_401_404_off_403_without_its_permission_400_and_out_of_range_pages()
    {
        var actual = factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Select(endpoint => (Path: "/" + (endpoint.RoutePattern.RawText ?? string.Empty).Trim('/'), Endpoint: endpoint))
            .Where(route => route.Path.StartsWith(FormsTestData.Forms + "/", StringComparison.Ordinal)
                && (route.Path == FormsTestData.Forms + "/overview"
                    || route.Endpoint.Metadata.GetMetadata<ControllerActionDescriptor>()?.ControllerTypeInfo.AsType()
                        == typeof(BusinessFormRecordsController)))
            .SelectMany(route => route.Endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()!.HttpMethods
                .Select(method => $"{method} {route.Path.Replace(":guid", "", StringComparison.Ordinal).ToLowerInvariant()}"))
            .Order(StringComparer.Ordinal);
        var expected = Routes.Select(route => $"{route.Method} {FormsTestData.Forms}{route.Route.ToLowerInvariant()}").Order(StringComparer.Ordinal);
        Assert.Equal(expected, actual);

        var world = await SeedAsync("Rutas");
        using var without = await FormsTestData.MemberAsync(factory, world.TenantId, permission: null);
        using var formsReader = await FormsTestData.MemberAsync(factory, world.TenantId, Permissions.Forms.Read);
        using var reader = await FormsTestData.MemberAsync(factory, world.TenantId, RecordsRead);
        // Exportar incluye leer (260): con solo formrecords.export se ve la planilla.
        using var exporter = await FormsTestData.MemberAsync(factory, world.TenantId, RecordsExport);
        using var anonymous = FormsTestData.Client(factory);
        // El dueño de una organización sin Formularios: tiene todos los permisos, y el módulo apagado lo esconde antes.
        using var off = FormsTestData.Client(factory);
        var offOwner = await AccountJourney.RegisterAsync(factory, off, Ct);
        await AccountJourney.AuthorizeAsync(off, "business", Ct,
            await OrganizationJourney.StageAsync(factory, offOwner, "Sin respuestas " + Guid.NewGuid().ToString("N")[..8], Ct));

        foreach (var (method, route, permission, body, invalid) in Routes)
        {
            var path = FormsTestData.Forms + route.Replace("{id}", world.FormId.ToString("D"), StringComparison.Ordinal)
                .Replace("{recordId}", world.Id(1).ToString("D"), StringComparison.Ordinal)
                .Replace("{fileId}", Guid.NewGuid().ToString("D"), StringComparison.Ordinal);
            // Las pruebas de archivos y comprobantes cubren los vínculos legítimos. Este registro de prueba no tiene adjuntos.
            var missingFile = route.Contains("{fileId}", StringComparison.Ordinal) || route == WorkflowPdfPath;
            var authorized = missingFile ? HttpStatusCode.NotFound : Success(method);
            var name = $"{method} {route}";
            await ExpectAsync(anonymous, HttpStatusCode.Unauthorized, "sin sesión");
            await ExpectAsync(off, HttpStatusCode.NotFound, "con Formularios apagado");
            await ExpectAsync(without, HttpStatusCode.Forbidden, "sin permisos");
            await ExpectAsync(formsReader, HttpStatusCode.Forbidden, $"solo con {Permissions.Forms.Read}");
            await ExpectAsync(reader, permission == RecordsExport ? HttpStatusCode.Forbidden : authorized, $"solo con {RecordsRead}");
            await ExpectAsync(exporter, authorized, $"solo con {RecordsExport}");
            await ExpectAsync(world.Client, authorized, "el dueño");
            if (invalid is null) continue;
            using var rejected = await SendAsync(world.Client, method, invalid is string query ? path + query : path,
                invalid is string ? body : invalid);
            var problem = await rejected.Content.ReadAsStringAsync(Ct);
            Assert.True(rejected.StatusCode == HttpStatusCode.BadRequest, $"{name} mal formado: {(int)rejected.StatusCode} {problem}");
            using var document = JsonDocument.Parse(problem);
            Assert.Equal(route == WorkflowPdfPath ? ApiErrorCodes.InvalidRequest : "Validation.Failed",
                document.RootElement.GetProperty("code").GetString());

            async Task ExpectAsync(HttpClient client, HttpStatusCode expected, string who)
            {
                using var response = await SendAsync(client, method, path, body);
                Assert.True(response.StatusCode == expected,
                    $"{name} {who}: {(int)response.StatusCode}, se esperaba {(int)expected} {await response.Content.ReadAsStringAsync(Ct)}");
            }
        }

        // Una página fuera de rango llega vacía, con el total real.
        foreach (var (method, path, body) in new (string, string, object?)[]
                 {
                     ("GET", FormsTestData.Forms + "/overview?page=99", null),
                     ("POST", $"{FormsTestData.Forms}/{world.FormId:D}/records/search", new { page = 99 }),
                     ("POST", $"{FormsTestData.Forms}/{world.FormId:D}/records/facet-options", new { dimension = "version", page = 99 }),
                 })
        {
            using var response = await SendAsync(world.Client, method, path, body);
            var text = await response.Content.ReadAsStringAsync(Ct);
            Assert.True(response.StatusCode == HttpStatusCode.OK, $"{method} {path}: {(int)response.StatusCode} {text}");
            using var page = JsonDocument.Parse(text);
            Assert.Empty(page.RootElement.GetProperty("items").EnumerateArray());
            Assert.True(page.RootElement.GetProperty("totalCount").GetInt32() > 0, $"{method} {path} perdió su total: {text}");
        }
    }

    [Fact]
    public async Task The_spreadsheet_goes_attached_with_its_name_in_utf8_without_storing_or_sniffing_it()
    {
        var world = await SeedAsync("Archivo");

        using var response = await world.Client.PostAsJsonAsync($"{FormsTestData.Forms}/{world.FormId}/records/export", new { }, Ct);

        Assert.True(response.StatusCode == HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        var disposition = response.Content.Headers.ContentDisposition;
        Assert.Equal("attachment", disposition?.DispositionType);
        // La versión activa se llama «Visita técnica»: el nombre con su tilde va en filename* (UTF-8), como lo arma ASP.NET.
        Assert.Matches(@"^Visita técnica-\d{4}-\d{2}-\d{2}\.xlsx$", disposition?.FileNameStar);
        Assert.Contains("filename*=UTF-8''Visita%20t%C3%A9cnica-", response.Content.Headers.GetValues("Content-Disposition").Single(),
            StringComparison.Ordinal);
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
    }

    /// <summary>
    /// Quien ve respuestas sin «ver formularios» ve solo los publicados, nunca el nombre de un borrador (79): un formulario que nunca
    /// se publicó no existe para él en ninguna ruta de las respuestas, ni en las columnas ni en el nombre del Excel. Quien diseña lo
    /// sigue viendo, con su planilla vacía.
    /// </summary>
    [Fact]
    public async Task A_form_never_published_does_not_exist_for_who_sees_records_without_forms_read()
    {
        var (owner, tenantId, _) = await FormsTestData.BusinessAsync(factory, "Borrador");
        using var client = owner;
        using var create = new HttpRequestMessage(HttpMethod.Post, FormsTestData.Forms)
        {
            Content = JsonContent.Create(new { name = "Aumentos secretos", audience = "Employees" }),
        };
        create.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
        using var created = await client.SendAsync(create, Ct);
        Assert.True(created.StatusCode == HttpStatusCode.Created, await created.Content.ReadAsStringAsync(Ct));
        var formId = (await created.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetGuid();
        var form = $"{FormsTestData.Forms}/{formId:D}";

        using var reader = await FormsTestData.MemberAsync(factory, tenantId, RecordsRead);
        using var exporter = await FormsTestData.MemberAsync(factory, tenantId, RecordsExport);
        using var designer = await FormsTestData.MemberAsync(factory, tenantId, Permissions.Forms.Read, RecordsRead);
        foreach (var (who, method, path, body) in new (HttpClient, string, string, object?)[]
                 {
                     (reader, "GET", $"{form}/records/columns", null),
                     (reader, "POST", $"{form}/records/search", new { }),
                     (reader, "POST", $"{form}/records/facets", new { dimensions = new[] { "company" } }),
                     (reader, "POST", $"{form}/records/dashboard", new { }),
                     (reader, "GET", $"{form}/dashboard-settings", null),
                     (exporter, "GET", $"{form}/records/columns", null),
                     (exporter, "POST", $"{form}/records/export", new { }),
                 })
        {
            using var response = await SendAsync(who, method, path, body);
            var text = await response.Content.ReadAsStringAsync(Ct);
            Assert.True(response.StatusCode == HttpStatusCode.NotFound, $"{method} {path}: {(int)response.StatusCode} {text}");
            Assert.DoesNotContain("Aumentos secretos", text, StringComparison.Ordinal);
        }

        foreach (var who in new[] { client, designer })
        {
            var columns = await who.GetFromJsonAsync<JsonElement>($"{form}/records/columns", Ct);
            Assert.Equal("Aumentos secretos", columns.GetProperty("formName").GetString());
        }
    }

    private static HttpStatusCode Success(string method) => method == "PUT" ? HttpStatusCode.NoContent : HttpStatusCode.OK;

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, string method, string path, object? body)
    {
        using var request = new HttpRequestMessage(new HttpMethod(method), path);
        if (method != "GET") request.Content = JsonContent.Create(body ?? new { });
        return await client.SendAsync(request, Ct);
    }
}

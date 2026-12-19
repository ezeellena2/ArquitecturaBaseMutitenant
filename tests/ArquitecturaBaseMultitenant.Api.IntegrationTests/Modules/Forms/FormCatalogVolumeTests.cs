using System.Data.Common;
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

/// <summary>
/// Volumen (E12, §11): un catálogo de 10.000 opciones. Listar, buscar, guardar una opción y exportar no traen todo para quedarse
/// con poco: cada lectura de las opciones, con el recorrido secuencial apagado, usa un índice y devuelve a lo sumo una tanda
/// (EXPLAIN ANALYZE, como <c>BrowserSessionAuthorizationTests</c>), y guardar una opción escribe y audita solo esa y sube la
/// versión del catálogo. Desde la E13, lo mismo con 20 campos por opción al importar, exportar, guardar y leer el detalle con
/// <c>presentationIssues</c>.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class FormCatalogVolumeTests(ApiFactory factory)
{
    private const string Catalogs = FormsTestData.Catalogs;
    private const int Options = FormCatalogLimits.MaxItems;
    private const int Fields = FormCatalogLimits.MaxFields;
    private const int SourceOptions = 50;
    private const int LargestRead = 1_000;
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Deletion_preview_reads_one_indexed_projection_for_ten_and_ten_thousand_options()
    {
        var capture = new ItemCommandCapture(includeHistory: true);
        using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddDbContext<ApplicationDbContext>(options => options.AddInterceptors(capture))));
        var (browser, tenant, _) = await FormsTestData.BusinessAsync(factory, host, "Lectura del historial");
        using var owner = browser;
        foreach (var size in new[] { 10, Options })
        {
            var catalog = await FormsTestData.CreateManualAsync(factory, tenant, $"Opciones {size}",
                [.. Enumerable.Range(1, size).Select(index => ($"C{index:D5}", $"Opción {index:D5}"))]);
            capture.Clear();
            var result = await ReadAsync(owner, $"{Catalogs}/{catalog.Id}/deletion");
            Assert.Equal(size, result.GetProperty("ownOptionCount").GetInt32());
            Assert.False(result.GetProperty("canDelete").GetBoolean());
            Assert.Equal("HistoryIncomplete", result.GetProperty("reason").GetString());
            var query = Assert.Single(capture.Reads());
            Assert.DoesNotContain("FormCatalogItems", query.Sql, StringComparison.Ordinal);
            var plan = Assert.Single(await PlansAsync(tenant, [query], "ANALYZE, BUFFERS", runtime: true));
            Assert.Equal(1d, plan.GetProperty("Actual Rows").GetDouble());
            Assert.Contains(Nodes(plan), node => node.TryGetProperty("Index Name", out var name)
                && name.GetString() == "PK_FormCatalogUses");
            Assert.DoesNotContain(Nodes(plan), node => node.GetProperty("Node Type").GetString() == "Seq Scan");
            TestContext.Current.TestOutputHelper!.WriteLine($"Opciones {size}, ms {plan.GetProperty("Actual Total Time")}, bloques en memoria {plan.GetProperty("Shared Hit Blocks")}");
        }
    }

    [Fact]
    public async Task Listing_searching_saving_one_option_and_exporting_ten_thousand_never_read_them_all()
    {
        var capture = new ItemCommandCapture();
        using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddDbContext<ApplicationDbContext>(options => options.AddInterceptors(capture))));
        using var client = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var owner = await AccountJourney.RegisterAsync(host, client, Ct);
        var tenantId = await OrganizationJourney.StageAsync(factory, owner, "Volumen " + Guid.NewGuid().ToString("N")[..8], Ct);
        await FormsTestData.EnableAsync(factory, tenantId);
        await AccountJourney.AuthorizeAsync(client, "business", Ct, tenantId);
        var catalog = await FormsTestData.CreateManualAsync(factory, tenantId, "Diez mil",
            [.. Enumerable.Range(1, Options).Select(index => ($"C{index:D5}", $"Opción {index:D5}"))]);
        await AnalyzeAsync();

        // Listar: la primera página y la última.
        capture.Clear();
        var first = await ReadAsync(client, $"{Catalogs}/{catalog.Id}/items?status=All");
        Assert.Equal(Options, first.GetProperty("totalCount").GetInt32());
        Assert.Equal(10, first.GetProperty("items").GetArrayLength());
        var last = await ReadAsync(client, $"{Catalogs}/{catalog.Id}/items?status=All&page={Options / 100}&pageSize=100");
        Assert.Equal($"C{Options:D5}", last.GetProperty("items")[99].GetProperty("code").GetString());
        await AssertBoundedAsync(tenantId, capture.Reads(), "listar");

        // Buscar: una sola, sin traer las demás.
        capture.Clear();
        var found = await ReadAsync(client, $"{Catalogs}/{catalog.Id}/items?status=All&search=09876");
        Assert.Equal(1, found.GetProperty("totalCount").GetInt32());
        await AssertBoundedAsync(tenantId, capture.Reads(), "buscar");

        // Guardar una opción: escribe y audita solo esa, y sube la versión del catálogo.
        var itemId = found.GetProperty("items")[0].GetProperty("id").GetGuid();
        var auditsBefore = await ItemAuditsAsync(tenantId, catalog.Id);
        uint version;
        capture.Clear();
        using (var saved = await client.PutAsJsonAsync($"{Catalogs}/{catalog.Id}", new
        {
            name = catalog.Name,
            isActive = true,
            version = catalog.Version,
            items = new[] { new { itemId, code = "C09876", text = "Opción cambiada", isActive = true } },
        }, Ct))
        {
            var body = await saved.Content.ReadAsStringAsync(Ct);
            Assert.True(saved.StatusCode == HttpStatusCode.OK, body);
            version = JsonDocument.Parse(body).RootElement.GetProperty("version").GetUInt32();
            Assert.NotEqual(catalog.Version, version);
        }
        Assert.Single(capture.Writes(), command => command.Sql.Contains("UPDATE tenant.\"FormCatalogItems\"", StringComparison.Ordinal));
        Assert.Equal(auditsBefore + 1, await ItemAuditsAsync(tenantId, catalog.Id));
        await AssertBoundedAsync(tenantId, capture.Reads(), "guardar una opción");

        // Mover una opción en el medio: lee solo la movida y su vecina, actualiza solo dos filas y no ensucia la auditoría.
        var middle = await ReadAsync(client, $"{Catalogs}/{catalog.Id}/items?status=All&page=51&pageSize=100");
        var movedId = middle.GetProperty("items")[0].GetProperty("id").GetGuid();
        var allAuditsBeforeMove = await AllItemAuditsAsync(tenantId);
        capture.Clear();
        using (var moved = await client.PutAsJsonAsync($"{Catalogs}/{catalog.Id}", new
        {
            name = catalog.Name,
            isActive = true,
            version,
            moves = new[] { new { itemId = movedId, direction = "Up" } },
        }, Ct))
        {
            var body = await moved.Content.ReadAsStringAsync(Ct);
            Assert.True(moved.StatusCode == HttpStatusCode.OK, body);
            version = JsonDocument.Parse(body).RootElement.GetProperty("version").GetUInt32();
        }
        Assert.Equal(2, capture.Writes().Count(command => command.Sql.Contains("UPDATE tenant.\"FormCatalogItems\"", StringComparison.Ordinal)));
        Assert.Equal(allAuditsBeforeMove, await AllItemAuditsAsync(tenantId));
        await AssertBoundedAsync(tenantId, capture.Reads(), "mover una opción");
        var afterMove = await ReadAsync(client, $"{Catalogs}/{catalog.Id}/items?status=All&page=50&pageSize=100");
        Assert.Equal("C05001", afterMove.GetProperty("items")[99].GetProperty("code").GetString());

        // Exportar: todas, de a tandas.
        capture.Clear();
        using (var exported = await client.GetAsync($"{Catalogs}/{catalog.Id}/export", Ct))
        {
            Assert.Equal(HttpStatusCode.OK, exported.StatusCode);
            Assert.True((await exported.Content.ReadAsByteArrayAsync(Ct)).Length > 0);
        }
        Assert.True(capture.Reads().Count >= Options / LargestRead, "Exportar lee las opciones de a tandas.");
        await AssertBoundedAsync(tenantId, capture.Reads(), "exportar");

        // Borrar la primera opción: cierra las posiciones contiguas y suma una sola entrada en la auditoría (el borrado).
        var firstItemId = first.GetProperty("items")[0].GetProperty("id").GetGuid();
        var allAuditsBeforeDelete = await AllItemAuditsAsync(tenantId);
        using (var deleted = await client.PutAsJsonAsync($"{Catalogs}/{catalog.Id}", new
        {
            name = catalog.Name,
            isActive = true,
            version,
            deleteItems = new[] { firstItemId },
        }, Ct))
        {
            var body = await deleted.Content.ReadAsStringAsync(Ct);
            Assert.True(deleted.StatusCode == HttpStatusCode.OK, body);
        }
        Assert.Equal(allAuditsBeforeDelete + 1, await AllItemAuditsAsync(tenantId));
        var afterDelete = await ReadAsync(client, $"{Catalogs}/{catalog.Id}/items?status=All");
        Assert.Equal(Options - 1, afterDelete.GetProperty("totalCount").GetInt32());
        Assert.Equal("C00002", afterDelete.GetProperty("items")[0].GetProperty("code").GetString());
        Assert.Equal(0, afterDelete.GetProperty("items")[0].GetProperty("position").GetInt32());
    }

    /// <summary>
    /// E13 (B10, «Volumen» de la spec): 10.000 opciones con 20 campos de todos los tipos, dos «De un catálogo», y un título en WhatsApp
    /// que no entra en una de cada cien. Importar el archivo entero revisa de a tandas y aplica con un índice sin leer más que las
    /// opciones del catálogo: reemplazar es atómico y decide sobre todas. Exportar lee de a tandas y subir lo exportado no da
    /// diferencias. Importar con una celda cambiada y guardar una opción escriben y auditan solo esa (C3), y el detalle cuenta lo que
    /// no entra y los valores de cada campo sin traer más de una tanda por lectura. Importar y exportar leen los campos sin contar los
    /// valores de cada clave, y de la fuente de un campo «De un catálogo» nunca traen los valores de sus propios campos.
    /// </summary>
    [Fact]
    public async Task Importing_exporting_saving_and_the_detail_of_ten_thousand_options_with_twenty_fields_never_read_them_all_at_once()
    {
        var capture = new ItemCommandCapture();
        using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddDbContext<ApplicationDbContext>(options => options.AddInterceptors(capture))));
        using var client = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var owner = await AccountJourney.RegisterAsync(host, client, Ct);
        var tenantId = await OrganizationJourney.StageAsync(factory, owner, "Campos " + Guid.NewGuid().ToString("N")[..8], Ct);
        await FormsTestData.EnableAsync(factory, tenantId);
        await AccountJourney.AuthorizeAsync(client, "business", Ct, tenantId);
        var source = await FormsTestData.CreateManualAsync(factory, tenantId, "Rubros",
            [.. Enumerable.Range(1, SourceOptions).Select(index => ($"R{index:D2}", $"Rubro {index:D2}"))]);
        var catalog = await FormsTestData.CreateManualAsync(factory, tenantId, "Proveedores",
            [.. Enumerable.Range(1, Fields).Select(field => new FormCatalogFieldInput(null, $"f{field}", null, $"Campo {field:D2}",
                TypeOf(field), TypeOf(field) == FormCatalogFieldType.Catalog ? source.Id : null, false, field == 1, null, null, null))],
            [.. Enumerable.Range(1, Options).Select(index => ($"C{index:D5}", $"Opción {index:D5}"))]);
        Guid FieldId(int field) => catalog.Fields.Single(saved => saved.Name == $"Campo {field:D2}").Id;
        string Place(int field) => "field:" + FieldId(field).ToString("D");
        var version = await PutAsync(client, catalog.Id, new
        {
            name = catalog.Name,
            isActive = true,
            version = catalog.Version,
            presentation = new { title = new[] { "text", Place(1) }, description = new[] { Place(19), Place(14) } },
        });
        await AnalyzeAsync();

        // Importar el archivo entero: cada opción recibe sus 20 valores, y cada uno es un cambio de la revisión.
        var file = Csv(changedOption: null);
        capture.Clear();
        var preview = await PreviewAsync(client, catalog.Id, file, "proveedores.csv", version);
        Assert.Equal((Options, 0, Options * Fields, 0, 0, 0), CountsOf(preview));
        await AssertBoundedAsync(tenantId, capture.Reads(), "revisar el archivo");
        AssertOnlyWhatIsUsed(capture.Reads(), source.Id, "revisar el archivo");
        capture.Clear();
        version = await ApplyAsync(client, catalog.Id, file, "proveedores.csv", version, preview.GetProperty("sha256").GetString()!);
        Assert.Equal(Options, capture.Writes().Count(IsItemUpdate));
        await AssertBoundedAsync(tenantId, capture.Reads(), "aplicar el archivo", largest: Options);
        await AnalyzeAsync();

        // Exportar: todas, de a tandas, con sus 20 columnas; subirlo de vuelta no da diferencias.
        capture.Clear();
        byte[] exported;
        using (var response = await client.GetAsync($"{Catalogs}/{catalog.Id}/export", Ct))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            exported = await response.Content.ReadAsByteArrayAsync(Ct);
        }
        Assert.True(capture.Reads().Count >= Options / LargestRead, "Exportar lee las opciones de a tandas.");
        await AssertBoundedAsync(tenantId, capture.Reads(), "exportar con campos");
        AssertOnlyWhatIsUsed(capture.Reads(), source.Id, "exportar con campos");
        capture.Clear();
        Assert.Equal((Options, Options, 0, 0, 0, 0), CountsOf(await PreviewAsync(client, catalog.Id, exported, "Proveedores.xlsx", version)));
        await AssertBoundedAsync(tenantId, capture.Reads(), "revisar lo exportado");

        // Importar con una celda cambiada: escribe y audita solo esa opción.
        var oneChanged = Csv(changedOption: 4_321);
        capture.Clear();
        var reviewed = await PreviewAsync(client, catalog.Id, oneChanged, "proveedores.csv", version);
        Assert.Equal((Options, Options - 1, 1, 0, 0, 0), CountsOf(reviewed));
        await AssertBoundedAsync(tenantId, capture.Reads(), "revisar una celda cambiada");
        AssertOnlyWhatIsUsed(capture.Reads(), source.Id, "revisar una celda cambiada");
        var auditsBefore = await ItemAuditsAsync(tenantId, catalog.Id);
        capture.Clear();
        version = await ApplyAsync(client, catalog.Id, oneChanged, "proveedores.csv", version, reviewed.GetProperty("sha256").GetString()!);
        Assert.Single(capture.Writes(), IsItemUpdate);
        Assert.Equal(auditsBefore + 1, await ItemAuditsAsync(tenantId, catalog.Id));
        await AssertBoundedAsync(tenantId, capture.Reads(), "aplicar una celda cambiada", largest: Options);

        // Guardar una opción con el delta de dos campos, uno único: escribe y audita solo esa.
        var itemId = (await ReadAsync(client, $"{Catalogs}/{catalog.Id}/items?status=All&search=05555")).GetProperty("items")[0]
            .GetProperty("id").GetGuid();
        auditsBefore = await ItemAuditsAsync(tenantId, catalog.Id);
        capture.Clear();
        await PutAsync(client, catalog.Id, new
        {
            name = catalog.Name,
            isActive = true,
            version,
            items = new[]
            {
                new
                {
                    itemId, code = "C05555", text = "Opción 05555", isActive = true,
                    fields = new Dictionary<Guid, string> { [FieldId(1)] = "Marca X05555", [FieldId(2)] = "Valor guardado" },
                },
            },
        });
        Assert.Single(capture.Writes(), IsItemUpdate);
        Assert.Equal(auditsBefore + 1, await ItemAuditsAsync(tenantId, catalog.Id));
        await AssertBoundedAsync(tenantId, capture.Reads(), "guardar una opción con campos");

        // El detalle: cuántas opciones activas no entran en WhatsApp, con sus ejemplos, y cuántas tienen valor en cada campo.
        var hundredth = (await ReadAsync(client, $"{Catalogs}/{catalog.Id}/items?status=All&search=00100")).GetProperty("items")[0]
            .GetProperty("id").GetGuid();
        capture.Clear();
        var detail = await ReadAsync(client, $"{Catalogs}/{catalog.Id}");
        var issues = detail.GetProperty("presentationIssues");
        Assert.Equal(Options / 100, issues.GetProperty("count").GetInt32());
        Assert.Equal(FormCatalogLimits.PresentationExamples, issues.GetProperty("examples").GetArrayLength());
        var example = issues.GetProperty("examples")[0];
        Assert.Equal((hundredth, "Opción 00100 · Marca muy larga 00100", "TitleTooLong"), (example.GetProperty("itemId").GetGuid(),
            example.GetProperty("text").GetString(), example.GetProperty("issue").GetString()));
        Assert.All(detail.GetProperty("fields").EnumerateArray(), field => Assert.Equal(Options, field.GetProperty("valuesCount").GetInt32()));
        Assert.True(capture.Reads().Count >= Options / LargestRead, "El detalle lee las opciones activas de a tandas.");
        await AssertBoundedAsync(tenantId, capture.Reads(), "el detalle con presentationIssues");
        Assert.DoesNotContain(capture.Reads(), read => ReadsValuesOf(read, source.Id));
        Assert.Contains(capture.Reads(), read => read.Sql.Contains("jsonb_object_agg", StringComparison.Ordinal));
        await AssertNoWholeValuesAsync(tenantId, capture.Reads(), "el detalle con presentationIssues");
    }

    [Fact]
    public async Task A_source_with_ten_thousand_options_and_a_presentation_without_fields_read_only_what_is_referenced()
    {
        var capture = new ItemCommandCapture();
        using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddDbContext<ApplicationDbContext>(options => options.AddInterceptors(capture))));
        using var client = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var owner = await AccountJourney.RegisterAsync(host, client, Ct);
        var tenantId = await OrganizationJourney.StageAsync(factory, owner, "Fuente grande " + Guid.NewGuid().ToString("N")[..8], Ct);
        await FormsTestData.EnableAsync(factory, tenantId);
        await AccountJourney.AuthorizeAsync(client, "business", Ct, tenantId);
        var source = await FormsTestData.CreateManualAsync(factory, tenantId, "Localidades",
        [
            ("L00001", "Centro"),
            .. Enumerable.Range(2, Options - 2).Select(index => ($"L{index:D5}", $"Localidad {index:D5}")),
            ($"L{Options:D5}", "Centro"),
        ]);
        const int smallCount = 20;
        var catalog = await FormsTestData.CreateManualAsync(factory, tenantId, "Sucursales",
        [
            new FormCatalogFieldInput(null, "loc", null, "Localidad", FormCatalogFieldType.Catalog, source.Id, false, false, null, null, null),
            new FormCatalogFieldInput(null, "obs", null, "Observación", FormCatalogFieldType.Text, null, false, false, null, null, null),
        ],
        [.. Enumerable.Range(1, smallCount).Select(index => ($"S{index:D2}", $"Sucursal {index:D2}"))]);
        var version = await PutAsync(client, catalog.Id, new
        {
            name = catalog.Name,
            isActive = true,
            version = catalog.Version,
            presentation = new { title = new[] { "text", "code" }, description = new[] { "detail" } },
        });
        await AnalyzeAsync();

        var csvBuilder = new StringBuilder("Código;Texto;Localidad;Observación");
        for (var index = 1; index <= smallCount; index++)
        {
            var locationCell = index == 1 ? "L00001" : $"Localidad {index * 400:D5}";
            csvBuilder.Append(CultureInfo.InvariantCulture, $"\r\nS{index:D2};Sucursal {index:D2};{locationCell};Nota {index}");
        }
        var csv = Encoding.UTF8.GetBytes(csvBuilder.ToString());

        capture.Clear();
        var preview = await PreviewAsync(client, catalog.Id, csv, "sucursales.csv", version);
        Assert.Equal((smallCount, 0, smallCount * 2, 0, 0, 0), CountsOf(preview));
        Assert.True(capture.Reads().Count <= 6, "Revisar no recorre en lotes las diez mil opciones de la fuente.");
        await AssertBoundedAsync(tenantId, capture.Reads(), "revisar contra fuente grande", largest: 50);
        AssertOnlyWhatIsUsed(capture.Reads(), source.Id, "revisar contra fuente grande");
        await AssertTextSearchStaysInTheSourceAsync(tenantId, capture.Reads(), Options, "revisar contra fuente grande");

        capture.Clear();
        version = await ApplyAsync(client, catalog.Id, csv, "sucursales.csv", version, preview.GetProperty("sha256").GetString()!);
        Assert.True(capture.Reads().Count <= 6, "Aplicar no recorre en lotes las diez mil opciones de la fuente.");
        await AssertBoundedAsync(tenantId, capture.Reads(), "aplicar contra fuente grande", largest: 50);

        capture.Clear();
        byte[] exported;
        using (var response = await client.GetAsync($"{Catalogs}/{catalog.Id}/export", Ct))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            exported = await response.Content.ReadAsByteArrayAsync(Ct);
        }
        Assert.True(capture.Reads().Count <= 6, "Exportar no recorre en lotes las diez mil opciones de la fuente.");
        await AssertBoundedAsync(tenantId, capture.Reads(), "exportar contra fuente grande", largest: 50);
        AssertOnlyWhatIsUsed(capture.Reads(), source.Id, "exportar contra fuente grande");

        // «Centro» está repetida en la fuente: se exportó por su código «L00001» y vuelve a importarse sin diferencias.
        Assert.Equal((smallCount, smallCount, 0, 0, 0, 0), CountsOf(await PreviewAsync(client, catalog.Id, exported, "Sucursales.xlsx", version)));

        capture.Clear();
        _ = await ReadAsync(client, $"{Catalogs}/{catalog.Id}");
        await AssertBoundedAsync(tenantId, capture.Reads(), "detalle sin campos en presentación", largest: 50);
        var presentationReads = capture.Reads().Where(read => read.Sql.Contains("ORDER BY", StringComparison.Ordinal)).ToList();
        Assert.NotEmpty(presentationReads);
        Assert.DoesNotContain(presentationReads, read => read.Sql.Contains("FieldValuesJson", StringComparison.Ordinal));
    }

    /// <summary>
    /// KAN-168, la otra punta: 10.000 filas que nombran por su texto 10.000 opciones distintas de una fuente de 10.000. Buscarlas de
    /// a una costaría una búsqueda por clave, y adentro de la transacción al aplicar; con más de las que busca de a una
    /// (<c>FormCatalogImportService.LookupLimit</c>), la fuente se lee entera una sola vez, de a tandas, al revisar, al aplicar y al
    /// exportar, sin la búsqueda por texto. Lo exportado se vuelve a revisar sin diferencias.
    /// </summary>
    [Fact]
    public async Task Ten_thousand_rows_naming_ten_thousand_options_of_a_source_read_it_whole_once_instead_of_searching_each()
    {
        var capture = new ItemCommandCapture();
        using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddDbContext<ApplicationDbContext>(options => options.AddInterceptors(capture))));
        using var client = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var owner = await AccountJourney.RegisterAsync(host, client, Ct);
        var tenantId = await OrganizationJourney.StageAsync(factory, owner, "Diez mil por texto " + Guid.NewGuid().ToString("N")[..8], Ct);
        await FormsTestData.EnableAsync(factory, tenantId);
        await AccountJourney.AuthorizeAsync(client, "business", Ct, tenantId);
        var source = await FormsTestData.CreateManualAsync(factory, tenantId, "Localidades",
            [.. Enumerable.Range(1, Options).Select(index => ($"L{index:D5}", $"Localidad {index:D5}"))]);
        var catalog = await FormsTestData.CreateManualAsync(factory, tenantId, "Sucursales",
            [new FormCatalogFieldInput(null, "loc", null, "Localidad", FormCatalogFieldType.Catalog, source.Id, false, false, null, null, null)],
            [.. Enumerable.Range(1, Options).Select(index => ($"S{index:D5}", $"Sucursal {index:D5}"))]);
        await AnalyzeAsync();
        var csv = new StringBuilder("Código;Texto;Localidad");
        for (var index = 1; index <= Options; index++)
            csv.Append(CultureInfo.InvariantCulture, $"\r\nS{index:D5};Sucursal {index:D5};Localidad {index:D5}");
        var file = Encoding.UTF8.GetBytes(csv.ToString());
        var wholeSource = (Options / LargestRead) + 1;

        capture.Clear();
        var preview = await PreviewAsync(client, catalog.Id, file, "sucursales.csv", catalog.Version);
        Assert.Equal((Options, 0, Options, 0, 0, 0), CountsOf(preview));
        AssertReadsTheSourceWholeOnce(capture.Reads(), source.Id, wholeSource, "revisar diez mil por texto");
        await AssertBoundedAsync(tenantId, capture.Reads(), "revisar diez mil por texto");
        AssertOnlyWhatIsUsed(capture.Reads(), source.Id, "revisar diez mil por texto");

        capture.Clear();
        var version = await ApplyAsync(client, catalog.Id, file, "sucursales.csv", catalog.Version, preview.GetProperty("sha256").GetString()!);
        Assert.Equal(Options, capture.Writes().Count(IsItemUpdate));
        AssertReadsTheSourceWholeOnce(capture.Reads(), source.Id, wholeSource, "aplicar diez mil por texto");
        await AssertBoundedAsync(tenantId, capture.Reads(), "aplicar diez mil por texto", largest: Options);
        await AnalyzeAsync();

        capture.Clear();
        byte[] exported;
        using (var response = await client.GetAsync($"{Catalogs}/{catalog.Id}/export", Ct))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            exported = await response.Content.ReadAsByteArrayAsync(Ct);
        }
        AssertReadsTheSourceWholeOnce(capture.Reads(), source.Id, wholeSource, "exportar diez mil por texto");
        await AssertBoundedAsync(tenantId, capture.Reads(), "exportar diez mil por texto");
        AssertOnlyWhatIsUsed(capture.Reads(), source.Id, "exportar diez mil por texto");
        Assert.Equal((Options, Options, 0, 0, 0, 0), CountsOf(await PreviewAsync(client, catalog.Id, exported, "Sucursales.xlsx", version)));
    }

    /// <summary>Seis de texto (el primero, único), cuatro enteros, tres decimales, tres fechas, dos de sí o no y dos de un catálogo.</summary>
    private static FormCatalogFieldType TypeOf(int field) => field switch
    {
        <= 6 => FormCatalogFieldType.Text,
        <= 10 => FormCatalogFieldType.WholeNumber,
        <= 13 => FormCatalogFieldType.DecimalNumber,
        <= 16 => FormCatalogFieldType.Date,
        <= 18 => FormCatalogFieldType.YesNo,
        _ => FormCatalogFieldType.Catalog,
    };

    /// <summary>
    /// La celda de un campo en una opción, como se escribe en el archivo: el primero, una marca única que en una de cada cien deja el
    /// título en más de 30; los números sin separadores, la fecha ISO, sí o no en inglés y la fuente por su código.
    /// </summary>
    private static string CellOf(int option, int field) => TypeOf(field) switch
    {
        FormCatalogFieldType.Text when field == 1 => option % 100 == 0 ? $"Marca muy larga {option:D5}" : $"Marca {option:D5}",
        FormCatalogFieldType.Text => $"Valor {field} de {option}",
        FormCatalogFieldType.WholeNumber or FormCatalogFieldType.DecimalNumber => (option * field).ToString(CultureInfo.InvariantCulture),
        FormCatalogFieldType.Date => new DateOnly(2026, 1, 1).AddDays((option + field) % 365).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        FormCatalogFieldType.YesNo => (option + field) % 2 == 0 ? bool.TrueString : bool.FalseString,
        _ => $"R{((option + field) % SourceOptions) + 1:D2}",
    };

    /// <summary>El archivo entero, con el código, el texto y los 20 campos por su nombre; en <paramref name="changedOption"/>, otro valor.</summary>
    private static byte[] Csv(int? changedOption)
    {
        var csv = new StringBuilder("Código;Texto");
        for (var field = 1; field <= Fields; field++) csv.Append(CultureInfo.InvariantCulture, $";Campo {field:D2}");
        for (var option = 1; option <= Options; option++)
        {
            csv.Append(CultureInfo.InvariantCulture, $"\r\nC{option:D5};Opción {option:D5}");
            for (var field = 1; field <= Fields; field++)
                csv.Append(';').Append(option == changedOption && field == 2 ? "Valor cambiado" : CellOf(option, field));
        }
        return Encoding.UTF8.GetBytes(csv.ToString());
    }

    private static (int RowsRead, int Unchanged, int Changed, int Added, int Deactivated, int Errors) CountsOf(JsonElement preview) => (
        preview.GetProperty("rowsRead").GetInt32(), preview.GetProperty("unchanged").GetInt32(),
        preview.GetProperty("changed").GetProperty("totalCount").GetInt32(), preview.GetProperty("added").GetProperty("totalCount").GetInt32(),
        preview.GetProperty("deactivated").GetProperty("totalCount").GetInt32(), preview.GetProperty("errors").GetProperty("totalCount").GetInt32());

    private static bool IsItemUpdate(CapturedCommand command) =>
        command.Sql.Contains("UPDATE tenant.\"FormCatalogItems\"", StringComparison.Ordinal);

    /// <summary>Revisar un archivo para reemplazar las opciones, con la versión que se leyó.</summary>
    private static async Task<JsonElement> PreviewAsync(HttpClient client, Guid catalogId, byte[] file, string fileName, uint version)
    {
        using var form = ImportForm(file, fileName, version);
        using var response = await client.PostAsync($"{Catalogs}/{catalogId}/imports/previews", form, Ct);
        return await OkAsync(response, "revisar " + fileName);
    }

    /// <summary>Aplicar lo revisado: el mismo archivo con su SHA-256 y la clave de idempotencia.</summary>
    private static async Task<uint> ApplyAsync(HttpClient client, Guid catalogId, byte[] file, string fileName, uint version, string sha256)
    {
        using var form = ImportForm(file, fileName, version);
        form.Add(new StringContent(sha256), "sha256");
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{Catalogs}/{catalogId}/imports") { Content = form };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
        using var response = await client.SendAsync(request, Ct);
        return (await OkAsync(response, "aplicar " + fileName)).GetProperty("version").GetUInt32();
    }

    private static MultipartFormDataContent ImportForm(byte[] file, string fileName, uint version) => new()
    {
        { new ByteArrayContent(file), "file", fileName },
        { new StringContent("Replace"), "mode" },
        { new StringContent(version.ToString(CultureInfo.InvariantCulture)), "version" },
    };

    private static async Task<uint> PutAsync(HttpClient client, Guid catalogId, object body)
    {
        using var response = await client.PutAsJsonAsync($"{Catalogs}/{catalogId}", body, Ct);
        return (await OkAsync(response, "guardar")).GetProperty("version").GetUInt32();
    }

    /// <summary>Las estadísticas de la tabla, como las deja el autovacuum después de una carga grande.</summary>
    private async Task AnalyzeAsync()
    {
        await using var connection = new NpgsqlConnection(factory.AdminConnectionString);
        await connection.OpenAsync(Ct);
        await using var analyze = new NpgsqlCommand("""ANALYZE tenant."FormCatalogItems" """, connection);
        await analyze.ExecuteNonQueryAsync(Ct);
    }

    private static async Task<JsonElement> ReadAsync(HttpClient client, string path)
    {
        using var response = await client.GetAsync(path, Ct);
        return await OkAsync(response, path);
    }

    private static async Task<JsonElement> OkAsync(HttpResponseMessage response, string step)
    {
        var body = await response.Content.ReadAsStringAsync(Ct);
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"{step}: {(int)response.StatusCode} {body}");
        return JsonDocument.Parse(body).RootElement.Clone();
    }

    /// <summary>
    /// Cada lectura de las opciones, con el recorrido secuencial apagado y la organización en el alcance: sin <c>Seq Scan</c> sobre
    /// la tabla y con a lo sumo <paramref name="largest"/> filas, una tanda salvo donde se decide sobre todas.
    /// </summary>
    private async Task AssertBoundedAsync(Guid tenantId, IReadOnlyList<CapturedCommand> reads, string step, int largest = LargestRead)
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
            var plan = (string)(await explain.ExecuteScalarAsync(Ct))!;
            using var document = JsonDocument.Parse(plan);
            var root = document.RootElement[0].GetProperty("Plan");
            Assert.False(SequentialOnItems(root), $"{step}: recorre toda la tabla de opciones\n{read.Sql}");
            Assert.True(root.GetProperty("Actual Rows").GetDouble() <= largest, $"{step}: trae más de {largest} filas\n{read.Sql}");
        }
    }

    /// <summary>
    /// Importar y exportar no cuentan los valores de cada clave (un <c>jsonb_each_text</c> sobre todas las opciones, para tirar la
    /// cuenta) ni traen el jsonb de los valores de las opciones de la fuente: de ella alcanzan la identidad, el código, el texto y el
    /// estado.
    /// </summary>
    private static void AssertOnlyWhatIsUsed(IReadOnlyList<CapturedCommand> reads, Guid sourceId, string step)
    {
        Assert.False(reads.Any(read => read.Sql.Contains("jsonb_each_text", StringComparison.Ordinal)), $"{step}: cuenta los valores de los campos");
        Assert.False(reads.Any(read => ReadsValuesOf(read, sourceId)), $"{step}: trae los valores de los campos de la fuente");
    }

    /// <summary>
    /// Lo que se lee de la fuente es ella entera, de a tandas, una sola vez (<paramref name="batches"/> lecturas a lo sumo), sin la
    /// búsqueda por texto, que con tantas claves la recorrería igual.
    /// </summary>
    private static void AssertReadsTheSourceWholeOnce(IReadOnlyList<CapturedCommand> reads, Guid sourceId, int batches, string step)
    {
        var sourceReads = reads.Count(read => read.Parameters.Any(parameter => parameter.Value is Guid id && id == sourceId));
        Assert.True(sourceReads <= batches, $"{step}: {sourceReads} lecturas de la fuente, más que leerla entera una vez ({batches})");
        Assert.DoesNotContain(reads, IsTextSearch);
    }

    /// <summary>
    /// La búsqueda por texto recorre solo las opciones de la fuente, con un índice del catálogo: lo que sacan los nodos sobre las
    /// opciones (las filas que siguen, más las que descarta su filtro) no pasa de <paramref name="sourceOptions"/>, aunque la tabla
    /// tenga las de las demás organizaciones, y no usa el índice de trigramas del texto, que es de todas.
    /// </summary>
    private async Task AssertTextSearchStaysInTheSourceAsync(Guid tenantId, IReadOnlyList<CapturedCommand> reads, int sourceOptions,
        string step)
    {
        List<CapturedCommand> searches = [.. reads.Where(IsTextSearch)];
        Assert.NotEmpty(searches);
        foreach (var plan in await PlansAsync(tenantId, searches, "ANALYZE"))
        {
            List<JsonElement> scans = [.. Nodes(plan).Where(node => node.TryGetProperty("Relation Name", out var relation)
                && relation.GetString() == "FormCatalogItems")];
            Assert.NotEmpty(scans);
            var visited = scans.Sum(scan => (scan.GetProperty("Actual Rows").GetDouble()
                + (scan.TryGetProperty("Rows Removed by Filter", out var removed) ? removed.GetDouble() : 0))
                * scan.GetProperty("Actual Loops").GetDouble());
            Assert.True(visited <= sourceOptions, $"{step}: la búsqueda por texto recorre {visited} opciones, más que la fuente\n{plan}");
            List<string> indexes = [.. Nodes(plan).Where(node => node.TryGetProperty("Index Name", out _))
                .Select(node => node.GetProperty("Index Name").GetString()!)];
            Assert.Contains(indexes, index => index.Contains("_TenantId_CatalogId", StringComparison.Ordinal));
            Assert.DoesNotContain("IX_FormCatalogItems_Search_Text", indexes);
        }
    }

    /// <summary>
    /// Ninguna lectura devuelve la columna <c>FieldValuesJson</c> entera (KAN-178): lo dice lo que sale del nodo de arriba del plan
    /// (<c>EXPLAIN VERBOSE</c>), así cuenta también una lectura que la trae además de armar solo algunas claves.
    /// </summary>
    private async Task AssertNoWholeValuesAsync(Guid tenantId, IReadOnlyList<CapturedCommand> reads, string step)
    {
        var plans = await PlansAsync(tenantId, reads, "VERBOSE");
        for (var index = 0; index < reads.Count; index++)
            Assert.False(plans[index].TryGetProperty("Output", out var outputs)
                && outputs.EnumerateArray().Any(output => IsWholeValues(output.GetString()!)),
                $"{step}: trae la columna FieldValuesJson entera\n{reads[index].Sql}");
    }

    /// <summary>El plan de cada lectura, con el recorrido secuencial apagado y la organización en el alcance, como el de los topes.</summary>
    private async Task<IReadOnlyList<JsonElement>> PlansAsync(Guid tenantId, IReadOnlyList<CapturedCommand> reads, string options, bool runtime = false)
    {
        await using var connection = new NpgsqlConnection(runtime ? factory.RuntimeConnectionString : factory.AdminConnectionString);
        await connection.OpenAsync(Ct);
        await using (var setup = new NpgsqlCommand("SET enable_seqscan = off; SELECT set_config('app.tenant_id', @tenant, false)", connection))
        {
            setup.Parameters.AddWithValue("tenant", tenantId.ToString("D"));
            await setup.ExecuteNonQueryAsync(Ct);
        }
        var plans = new List<JsonElement>();
        foreach (var read in reads)
        {
            await using var explain = new NpgsqlCommand($"EXPLAIN ({options}, FORMAT JSON) " + read.Sql, connection);
            foreach (var (name, value) in read.Parameters) explain.Parameters.AddWithValue(name, value);
            using var document = JsonDocument.Parse((string)(await explain.ExecuteScalarAsync(Ct))!);
            plans.Add(document.RootElement[0].GetProperty("Plan").Clone());
        }
        return plans;
    }

    private static IEnumerable<JsonElement> Nodes(JsonElement node) =>
        node.TryGetProperty("Plans", out var children)
            ? [node, .. children.EnumerateArray().SelectMany(Nodes)]
            : [node];

    /// <summary>
    /// La búsqueda por texto de las opciones de una fuente (<c>ListOptionsByTextsAsync</c>): la única lectura de las opciones que
    /// normaliza su texto en la base.
    /// </summary>
    private static bool IsTextSearch(CapturedCommand read) => read.Sql.Contains("normalize(", StringComparison.Ordinal);

    /// <summary>Si lo que sale del plan es la columna entera, con su tabla o sin ella, y con o sin pasarla a texto.</summary>
    private static bool IsWholeValues(string output)
    {
        var column = output.Trim('(', ')').Replace("::text", string.Empty, StringComparison.Ordinal).Trim('(', ')');
        var dot = column.LastIndexOf('.');
        return string.Equals(dot < 0 ? column : column[(dot + 1)..], "\"FieldValuesJson\"", StringComparison.Ordinal);
    }

    private static bool ReadsValuesOf(CapturedCommand read, Guid catalogId) =>
        read.Sql.Contains("FieldValuesJson", StringComparison.Ordinal)
        && read.Parameters.Any(parameter => parameter.Value is Guid id && id == catalogId);

    private static bool SequentialOnItems(JsonElement node) =>
        node.GetProperty("Node Type").GetString() == "Seq Scan" && node.TryGetProperty("Relation Name", out var relation)
            && relation.GetString() == "FormCatalogItems"
        || node.TryGetProperty("Plans", out var children) && children.EnumerateArray().Any(SequentialOnItems);

    private async Task<long> ItemAuditsAsync(Guid tenantId, Guid catalogId)
    {
        await using var connection = new NpgsqlConnection(factory.AdminConnectionString);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand("""
            SELECT set_config('app.tenant_id', @tenant, false);
            SELECT count(*) FROM tenant."AuditEntries" audit JOIN tenant."FormCatalogItems" item ON audit."EntityId" = item."Id"
            WHERE item."CatalogId" = @catalog
            """, connection);
        command.Parameters.AddWithValue("tenant", tenantId.ToString("D"));
        command.Parameters.AddWithValue("catalog", catalogId);
        await using var reader = await command.ExecuteReaderAsync(Ct);
        await reader.NextResultAsync(Ct);
        await reader.ReadAsync(Ct);
        return reader.GetInt64(0);
    }

    private async Task<long> AllItemAuditsAsync(Guid tenantId)
    {
        await using var connection = new NpgsqlConnection(factory.AdminConnectionString);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand("""
            SELECT set_config('app.tenant_id', @tenant, false);
            SELECT count(*) FROM tenant."AuditEntries" WHERE "EntityType" = 'FormCatalogItem'
            """, connection);
        command.Parameters.AddWithValue("tenant", tenantId.ToString("D"));
        await using var reader = await command.ExecuteReaderAsync(Ct);
        await reader.NextResultAsync(Ct);
        await reader.ReadAsync(Ct);
        return reader.GetInt64(0);
    }

    private sealed record CapturedCommand(string Sql, (string Name, object Value)[] Parameters);

    /// <summary>Guarda los comandos que tocan las opciones: las lecturas para su plan y las escrituras para contarlas.</summary>
    private sealed class ItemCommandCapture(bool includeHistory = false) : DbCommandInterceptor
    {
        private readonly List<CapturedCommand> _commands = [];

        internal void Clear()
        {
            lock (_commands) _commands.Clear();
        }

        internal IReadOnlyList<CapturedCommand> Reads()
        {
            lock (_commands)
                return [.. _commands.Where(command => command.Sql.TrimStart().StartsWith("SELECT", StringComparison.Ordinal)
                    && !command.Sql.TrimEnd().TrimEnd(';').Contains(';', StringComparison.Ordinal))];
        }

        internal IReadOnlyList<CapturedCommand> Writes()
        {
            lock (_commands)
                return [.. _commands.Where(command => !command.Sql.TrimStart().StartsWith("SELECT", StringComparison.Ordinal))
                    .SelectMany(command => command.Sql.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                        .Select(statement => command with { Sql = statement }))];
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData,
            InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            Capture(command);
            return ValueTask.FromResult(result);
        }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command, CommandEventData eventData,
            InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            Capture(command);
            return ValueTask.FromResult(result);
        }

        public override ValueTask<InterceptionResult<object>> ScalarExecutingAsync(DbCommand command, CommandEventData eventData,
            InterceptionResult<object> result, CancellationToken cancellationToken = default)
        {
            Capture(command);
            return ValueTask.FromResult(result);
        }

        private void Capture(DbCommand command)
        {
            if (!command.CommandText.Contains("\"FormCatalogItems\"", StringComparison.Ordinal)
                && !(includeHistory && command.CommandText.Contains("\"FormCatalogUses\"", StringComparison.Ordinal))) return;
            lock (_commands)
                _commands.Add(new(command.CommandText, [.. command.Parameters.Cast<DbParameter>()
                    .Select(parameter => (parameter.ParameterName, parameter.Value ?? DBNull.Value))]));
        }
    }
}

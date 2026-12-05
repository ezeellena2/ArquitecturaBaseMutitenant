using System.Data.Common;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using ClosedXML.Excel;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

/// <summary>
/// KAN-303: exportar lee las opciones de a 1.000 por posición. Si entre la primera tanda y la segunda alguien borra una opción,
/// las posiciones se renumeran y la que estaba en la 1.000 pasa a la 999: la planilla salía sin ella. Ahora la exportación lee todas
/// las tandas bajo el bloqueo del catálogo que toma cada edición, así el borrado espera a que termine de leer.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class FormCatalogExportRaceTests(ApiFactory factory)
{
    private const int Options = 1_001;
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Deleting_an_option_between_export_batches_neither_skips_nor_repeats_options()
    {
        var between = new BetweenBatches();
        using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddDbContext<ApplicationDbContext>(options => options.AddInterceptors(between))));
        using var client = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var owner = await AccountJourney.RegisterAsync(host, client, Ct);
        var tenantId = await OrganizationJourney.StageAsync(factory, owner, "Foto " + Guid.NewGuid().ToString("N")[..8], Ct);
        await FormsTestData.EnableAsync(factory, tenantId);
        await AccountJourney.AuthorizeAsync(client, "business", Ct, tenantId);
        string[] codes = [.. Enumerable.Range(1, Options).Select(index => $"C{index:D5}")];
        var catalog = await FormsTestData.CreateManualAsync(factory, tenantId, "Productos",
            [.. codes.Select(code => (code, "Opción " + code))]);

        // La opción de la posición 10 (la undécima), la que Beto borra mientras Ana exporta.
        using var page = await client.GetAsync($"{FormsTestData.Catalogs}/{catalog.Id}/items?status=All&page=2&pageSize=10", Ct);
        var item = JsonDocument.Parse(await page.Content.ReadAsStringAsync(Ct)).RootElement.GetProperty("items")[0];
        Assert.Equal("C00011", item.GetProperty("code").GetString());
        var deletedId = item.GetProperty("id").GetGuid();
        var lockKey = AdvisoryLockKeys.For(tenantId, "forms-catalog", catalog.Id);
        Task<HttpResponseMessage>? deleting = null;
        between.Arm(async () =>
        {
            deleting = client.PutAsJsonAsync($"{FormsTestData.Catalogs}/{catalog.Id}", new
            {
                name = catalog.Name,
                isActive = true,
                version = catalog.Version,
                deleteItems = new[] { deletedId },
            }, Ct);
            // Sigue cuando el borrado terminó (sin el arreglo) o cuando quedó esperando el bloqueo del catálogo (con el arreglo).
            // Se espera la que ganó: si la espera del bloqueo vence, el test falla en vez de seguir sin la carrera.
            await await Task.WhenAny(deleting, FormsTestData.WaitForLockWaitersAsync(factory, lockKey, 1));
        });

        using var exported = await client.GetAsync($"{FormsTestData.Catalogs}/{catalog.Id}/export", Ct);

        Assert.Equal(HttpStatusCode.OK, exported.StatusCode);
        Assert.True(between.Fired, "La exportación no llegó a leer una segunda tanda.");
        using (var deleted = await deleting!)
            Assert.Equal(HttpStatusCode.OK, deleted.StatusCode);
        using var workbook = new XLWorkbook(await exported.Content.ReadAsStreamAsync(Ct));
        var exportedCodes = workbook.Worksheets.First().RowsUsed().Skip(1).Select(row => row.Cell(1).GetString()).ToArray();
        // El borrado esperó la lectura: también está la borrada, y la de la posición 1.000 no se saltea.
        Assert.Equal(codes, exportedCodes);
    }

    /// <summary>Antes de la segunda tanda (la que pagina con «posición mayor que»), corre una vez lo que se le armó.</summary>
    private sealed class BetweenBatches : DbCommandInterceptor
    {
        private Func<Task>? _armed;

        internal bool Fired { get; private set; }

        internal void Arm(Func<Task> work) => _armed = work;

        public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("\"FormCatalogItems\"", StringComparison.Ordinal)
                && command.CommandText.Contains("\"Position\" > @", StringComparison.Ordinal)
                && Interlocked.Exchange(ref _armed, null) is { } work)
            {
                Fired = true;
                await work();
            }
            return result;
        }
    }
}

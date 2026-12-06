using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using static ArquitecturaBaseMultitenant.Api.IntegrationTests.Tenancy.ReportDatasetJourney;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

/// <summary>
/// ADR 0074, pilar 2: <c>form_catalogs@1</c> es del módulo Formularios y cuenta los catálogos de la organización por estado y
/// origen, sumando las opciones de los que se cargan a mano.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class FormCatalogDatasetTests(ApiFactory factory)
{
    [Fact]
    public Task The_dataset_belongs_to_the_module() =>
        AssertDeclaredAsync(factory, "form_catalogs@1", [Permissions.Forms.CatalogsRead], "forms");

    [Fact]
    public async Task Catalogs_count_by_status_and_add_the_options_of_the_manual_ones()
    {
        var (_, own, other) = await TwoOrganizationsAsync(factory, "Catálogos");
        await SeedAsync(factory, own, context =>
        {
            var colors = FormCatalog.CreateManual("Colores", null, FormCatalogValueType.Text);
            var sizes = FormCatalog.CreateManual("Talles", null, FormCatalogValueType.Text);
            sizes.Deactivate();
            context.AddRange(colors, sizes, FormCatalog.CreateMembers("Miembros", null, new FormCatalogFilters(1, [], true, null, null, null)));
            context.AddRange(FormCatalogItem.Create(colors, 0, "R", "Rojo", null, null, true, 0).Value,
                FormCatalogItem.Create(colors, 0, "V", "Verde", null, null, true, 1).Value,
                FormCatalogItem.Create(sizes, 0, "S", "Chico", null, null, true, 0).Value);
        });
        await SeedAsync(factory, other, context => context.Add(FormCatalog.CreateManual("Ajeno", null, FormCatalogValueType.Text)));

        var byStatus = await RunAsync(factory, own, Query("form_catalogs", [], ["status"], "count", "options"));
        Assert.Equal([("Active", 2m, 2m), ("Inactive", 1m, 1m)], Triples(byStatus));

        var manual = await RunAsync(factory, own, Query("form_catalogs",
            [new ReportFilter("source", ReportFilterOperator.Eq, Value: "manual")], [], "count"));
        Assert.Equal(2m, manual.Rows.Single()[0]);
    }
}

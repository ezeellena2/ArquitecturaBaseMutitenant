using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.Tenancy;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Catalogs;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;
using ArquitecturaBaseMultitenant.Domain.Forms;
using FormCatalogStoredItemRow = ArquitecturaBaseMultitenant.Application.Modules.Forms.Models.FormCatalogStoredItemRow;
using FormPersonDataActiveRow = ArquitecturaBaseMultitenant.Application.Modules.Forms.Models.FormPersonDataActiveRow;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Forms;

/// <summary>
/// Las opciones de la vista previa (§4 y flujo 6 de la E12): un nombre de más de 30 caracteres se corta con «…» (36) y va entero
/// en el detalle (11 y 21), delante de lo que se pidió mostrar; el detalle pedido va separado por comas y no pasa sus 300
/// caracteres; las condiciones llegan al directorio con «Sin incluir a quien lo recibe».
/// </summary>
public sealed class FormCatalogPreviewBuilderTests
{
    [Fact]
    public void A_long_name_is_cut_and_goes_whole_in_the_detail_before_what_was_asked_to_show()
    {
        const string name = "María de los Ángeles Fernández Ruiz";

        var cut = FormCatalogPreviewBuilder.Option(name, []);
        Assert.Equal(30, cut.Text.Length);
        Assert.EndsWith("…", cut.Text, StringComparison.Ordinal);
        Assert.Equal(name, cut.Detail);

        var withRoles = FormCatalogPreviewBuilder.Option(name, ["Ventas", "Compras"]);
        Assert.Equal(name + " · Ventas, Compras", withRoles.Detail);

        var shortName = FormCatalogPreviewBuilder.Option("Laura Ríos", ["VIP", "Mayorista"]);
        Assert.Equal(("Laura Ríos", "VIP, Mayorista"), (shortName.Text, shortName.Detail));
        Assert.Null(FormCatalogPreviewBuilder.Option("Laura Ríos", []).Detail);
    }

    [Fact]
    public void The_detail_never_passes_its_300_characters()
    {
        var detail = FormCatalogPreviewBuilder.Option("Laura", [.. Enumerable.Range(0, 60).Select(index => $"Rol {index:00}")]).Detail!;

        Assert.Equal(FormsTextLimits.OptionDetail, detail.Length);
        Assert.EndsWith(FormOptionTitle.Ellipsis, detail, StringComparison.Ordinal);
    }

    [Fact]
    public void Member_conditions_reach_the_directory_with_the_recipient_left_out()
    {
        var sales = Guid.NewGuid();
        var laura = Guid.NewGuid();
        var filters = new FormCatalogFilters(MembersCatalogSource.Version,
        [
            new FormCatalogCondition(MembersCatalogSource.Role, FormCatalogOperators.HasNone, [sales.ToString()]),
            new FormCatalogCondition(MembersCatalogSource.Name, FormCatalogOperators.EqualTo, ["Laura Ríos"]),
            new FormCatalogCondition(MembersCatalogSource.Active, FormCatalogOperators.Is, ["false"]),
        ], ExcludeRecipient: true, MembersCatalogSource.Company, new FormCatalogFilterSort(MembersCatalogSource.Name, true), laura);

        var query = FormCatalogPreviewBuilder.MembersQuery(filters, 200);

        Assert.Equal(200, query.Limit);
        Assert.Equal(laura, query.ExcludedMemberId);
        Assert.Equal([sales], Assert.Single(query.Roles).Ids);
        Assert.False(query.Roles[0].Include);
        Assert.Equal(new MemberDirectoryNameCondition("Laura Ríos", Exact: true), Assert.Single(query.Names));
        Assert.Equal([false], query.Active);
        Assert.Equal(MemberDirectoryDetail.Companies, query.Detail);
        Assert.True(query.Descending);
        Assert.Null(FormCatalogPreviewBuilder.MembersQuery(filters with { ExcludeRecipient = false }, 200).ExcludedMemberId);
    }

    /// <summary>
    /// «Como si lo recibiera» (E16, B9): la persona de ejemplo va con sus valores ya leídos por su membresía, sin buscar ninguna cuenta;
    /// «Lista» con las opciones de su zona, «Le falta el dato» con cuál, «El filtro no funciona» con un dato dado de baja; sin persona,
    /// la vista oficial, solo con los fijos; y una presentación que no sirve no se arma.
    /// </summary>
    [Fact]
    public async Task The_sample_person_gets_ready_missing_data_or_a_broken_filter_without_reading_any_account()
    {
        var harness = new FormOfferBuilderTests.OfferTestHarness();
        var zonesId = Guid.NewGuid();
        var providersId = Guid.NewGuid();
        var north = Guid.NewGuid();
        var south = Guid.NewGuid();
        var zoneField = new FormCatalogField(Guid.NewGuid(), "zona", "Zona", FormCatalogFieldType.Catalog, zonesId, false, false, null, null,
            null, 0, true, FormCatalogFieldRole.Filter);
        var zone = new FormPersonDataActiveRow(Guid.NewGuid(), "Zona", FormPersonDataType.Catalog, zonesId, "zona");
        harness.AddManualCatalog(zonesId, "Zonas",
        [
            new FormCatalogStoredItemRow(north, "N", "N", "Norte", null, null, 0, true),
            new FormCatalogStoredItemRow(south, "S", "S", "Sur", null, null, 1, true),
        ]);
        harness.AddManualCatalog(providersId, "Proveedores",
            [Provider(0, "Frigorífico Norte", north), Provider(1, "Lácteos Sur", south), Provider(2, "Frigorífico Sur", south)],
            fields: [zoneField]);
        harness.PersonData.Add(zone);
        var catalog = harness.CatalogReader.Catalogs[providersId];
        var question = new StructuredFormQuestion(Guid.Empty, StructuredQuestionType.Choice, string.Empty, null, false, null, null, null, null,
            providersId, null, [], [new StructuredOptionFilter(zoneField.Id, zone.Id, null)]);
        var builder = harness.Builder;

        var ready = await builder.PreviewForSampleAsync(question, catalog, new Dictionary<Guid, string> { [zone.Id] = south.ToString("D") }, Ct);
        Assert.Null(ready!.Outcome.ProblemCode);
        Assert.Equal(["Lácteos Sur", "Frigorífico Sur"], ready.Options.Select(option => option.Text));

        var missing = await builder.PreviewForSampleAsync(question, catalog, new Dictionary<Guid, string>(), Ct);
        Assert.Equal((FormOfferErrors.RecipientDataMissingCode, "Zona"), (missing!.Outcome.ProblemCode, missing.Outcome.DataName));
        Assert.Empty(missing.Options);

        var official = await builder.PreviewForSampleAsync(question, catalog, null, Ct);
        Assert.Equal(3, official!.Options.Count);

        Assert.Null(await builder.PreviewForSampleAsync(question with { Presentation = new StructuredOptionPresentation([], []) }, catalog,
            null, Ct));

        harness.PersonData.Clear();
        var broken = await builder.PreviewForSampleAsync(question, catalog, new Dictionary<Guid, string> { [zone.Id] = north.ToString("D") }, Ct);
        Assert.Equal(FormOfferErrors.FilterUnavailableCode, broken!.Outcome.ProblemCode);
        Assert.Empty(broken.Options);
        Assert.Empty(harness.PersonDataReads);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static FormCatalogStoredItemRow Provider(int position, string text, Guid zone) =>
        new(Guid.NewGuid(), $"P{position}", $"P{position}", text, null, null, position, true, $$"""{"zona": "{{zone:D}}"}""");
}

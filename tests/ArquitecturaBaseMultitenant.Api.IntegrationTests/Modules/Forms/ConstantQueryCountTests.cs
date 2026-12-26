using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

[Collection(ApiTestGroup.Name)]
public sealed class ConstantQueryCountTests(ApiFactory factory)
{
    [Fact]
    [ConstantQueryRoute("GET /api/organization/forms/catalogs")]
    [ConstantQueryRoute("GET /api/organization/forms")]
    [ConstantQueryRoute("POST /api/organization/forms/{id}/records/search")]
    public async Task Catalog_form_and_record_lists_make_the_same_queries_for_ten_or_one_hundred_rows()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var fixture = new FormListQueryFixture(factory);
        await fixture.SeedAsync(factory, ct);

        foreach (var list in fixture.Lists)
        {
            // La ruta del contrato, no la dirección con el id: es la clave de la línea base de GrowingTablePaging.
            var route = list.Table switch
            {
                "FormCatalogs" => "GET /api/organization/forms/catalogs",
                "FormDefinitions" => "GET /api/organization/forms",
                _ => "POST /api/organization/forms/{id}/records/search",
            };
            var (small, large) = await ConstantQueryCount.AssertAsync(fixture.Recorder, route,
                pageSize => fixture.AssertPageAsync(list, pageSize, ct));
            if (list.Table == "FormRecords")
            {
                AssertOneFileRead(small, ConstantQueryCount.Rows);
                AssertOneFileRead(large, ConstantQueryCount.Rows * 10);
            }
        }
    }

    [Fact]
    public async Task Entry_reads_a_constant_number_of_queries_for_one_or_twelve_manual_catalogs()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var fixture = new FormListQueryFixture(factory);
        var (small, large) = await fixture.SeedEntryFormsAsync(factory, ct);

        var (_, largeReads) = await ConstantQueryCount.AssertAsync(fixture.Recorder, "GET /api/organization/forms/{id}/entry",
            () => fixture.AssertEntryAsync(small, 1, ct), () => fixture.AssertEntryAsync(large, 12, ct));

        Assert.Single(largeReads, read => read.Sql.Contains("jsonb_to_recordset", StringComparison.Ordinal));
        Assert.Single(largeReads, read => read.Sql.Contains("\"FormCatalogItems\"", StringComparison.Ordinal)
            && !read.Sql.Contains("jsonb_to_recordset", StringComparison.Ordinal));
    }

    /// <summary>
    /// El filtro «Carpeta», para quien ve todas y para quien solo carga, que las recibe por sus formularios, y los formularios que se pueden
    /// sumar a una carpeta.
    /// </summary>
    [Fact]
    [ConstantQueryRoute("GET /api/organization/forms/folders/options")]
    [ConstantQueryRoute("GET /api/organization/forms/folders/{id}/forms")]
    public async Task Folder_options_and_assignable_forms_make_the_same_queries_for_ten_or_one_hundred_rows()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var stage = await FormQueryCountStage.OpenAsync(factory, "Consultas de carpetas");
        using var loader = await FormsTestData.MemberAsync(factory, stage.Host, stage.TenantId, Permissions.Forms.RecordsCreate);
        var root = FormFolder.Create(null, "Carpeta principal").Value;
        await stage.SaveAsync((db, _, _) =>
        {
            db.Add(root);
            for (var index = 1; index <= FormQueryCountStage.Volume; index++)
            {
                var folder = FormFolder.Create(index % 2 == 0 ? root.Id : null, $"Carpeta {index:D3}").Value;
                var form = FormQueryCountStage.Publish(db, $"Formulario {index:D3}", $"F{index:D3}", stage.OwnerId,
                    FormQueryCountStage.TextQuestion());
                db.AddRange(folder, FormFolderForm.Create(folder.Id, form.Id, FormQueryCountStage.StartUtc, stage.OwnerId));
            }

            return Task.CompletedTask;
        }, ct);

        const string options = "/api/organization/forms/folders/options";
        await stage.AssertGetAsync("GET " + options, options, ct);
        await ConstantQueryCount.AssertAsync(stage.Recorder, "GET " + options,
            size => ConstantQueryCount.GetPageAsync(loader, options, size, ct));
        await stage.AssertGetAsync("GET /api/organization/forms/folders/{id}/forms",
            $"/api/organization/forms/folders/{root.Id:D}/forms", ct);
    }

    private static void AssertOneFileRead(RequestSqlRecorder.Command[] reads, int pageSize)
    {
        var files = Assert.Single(reads, read => read.Sql.Contains("\"FormRecordFiles\"", StringComparison.Ordinal));
        var ids = Assert.Single(files.Parameters.Select(parameter => parameter.Value).OfType<Guid[]>());
        Assert.Equal(pageSize, ids.Length);
        Assert.DoesNotContain(@"""StorageKey""", files.Sql, StringComparison.Ordinal);
    }
}

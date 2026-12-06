using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Tenancy;

/// <summary>
/// La parte de Formularios en la matriz (E12): el catálogo de otra organización responde 404 en cada ruta con id, igual que uno
/// inventado, sin datos ni efectos; la revisión y aplicar una importación también, con el archivo que mandaría el front. Las
/// respuestas (E15, B11): el formulario de otra organización responde 404 en cada ruta, con el cuerpo que mandaría el front, y su
/// respuesta también, aun bajo un formulario propio, igual que una inventada.
/// </summary>
public sealed partial class RouteIsolationMatrixTests
{
    private const string FormsRoot = "/api/organization/forms/catalogs";
    private const string DefinitionsRoot = "/api/organization/forms";
    private const string FormsPending = "Las rutas de formularios y used-by responden 501 hasta B3, B4, B5 y B7: todavía no hay datos de nadie";
    private const string PersonDataRoot = "/api/organization/forms/person-data";
    private const string PersonDataPending =
        "Los datos de las personas (E16) responden 501 hasta B3, B4 y B12: todavía no hay datos de nadie";
    private static readonly DateTime FormsRecordsStartUtc = new(2026, 11, 2, 13, 0, 0, DateTimeKind.Utc);

    static partial void AddFormsCases(Dictionary<string, RouteCase> cases)
    {
        static string ForeignPath(World w) => $"{FormsRoot}/{w.B("forms.catalog")}";
        static Probe As(string path, object? body = null) => new(Caller.Business, path, body);

        cases[$"GET {FormsRoot}/{{id:guid}}"] = Foreign(w => As(ForeignPath(w)));
        cases[$"PUT {FormsRoot}/{{id:guid}}"] = Foreign(w => As(ForeignPath(w), new { name = "Matriz", isActive = true, version = 1 }));
        cases[$"GET {FormsRoot}/{{id:guid}}/items"] = Foreign(w => As(ForeignPath(w) + "/items"));
        cases[$"POST {FormsRoot}/{{id:guid}}/imports/previews"] = Foreign(w => As(ForeignPath(w) + "/imports/previews", ImportForm(null)));
        cases[$"POST {FormsRoot}/{{id:guid}}/imports"] = Foreign(w => As(ForeignPath(w) + "/imports", ImportForm(new string('0', 64))));
        cases[$"GET {FormsRoot}/{{id:guid}}/export"] = Foreign(w => As(ForeignPath(w) + "/export"));
        // «Como si lo recibiera» y el máximo (E16, B9): el catálogo ajeno, sin filtros que decidan antes.
        cases[$"POST {FormsRoot}/{{id:guid}}/offer-previews"] = Foreign(w => As(ForeignPath(w) + "/offer-previews", new { multiple = false }));
        cases[$"POST {FormsRoot}/{{id:guid}}/offer-maximums"] = Foreign(w => As(ForeignPath(w) + "/offer-maximums", new { multiple = false }));

        // Las respuestas (E15): el formulario ajeno, y la respuesta ajena bajo el formulario ajeno y bajo uno propio.
        static string Form(World w) => $"{DefinitionsRoot}/{w.B("forms.definition")}";
        static string ForeignRecord(World w) => $"{Form(w)}/records/{w.B("forms.record")}";
        static string OwnFormForeignRecord(World w) => $"{DefinitionsRoot}/{w.A("forms.definition")}/records/{w.B("forms.record")}";
        cases[$"GET {DefinitionsRoot}/{{id:guid}}/records/columns"] = Foreign(w => As(Form(w) + "/records/columns"));
        cases[$"POST {DefinitionsRoot}/{{id:guid}}/records/search"] = Foreign(w => As(Form(w) + "/records/search", new { }));
        cases[$"POST {DefinitionsRoot}/{{id:guid}}/records/facets"] = Foreign(w => As(Form(w) + "/records/facets",
            new { dimensions = new[] { "company", "respondent" } }));
        cases[$"POST {DefinitionsRoot}/{{id:guid}}/records/facet-options"] = Foreign(w => As(Form(w) + "/records/facet-options",
            new { dimension = "respondent" }));
        cases[$"GET {DefinitionsRoot}/{{id:guid}}/records/{{recordid:guid}}"] = Foreign(w => As(ForeignRecord(w)),
            w => As(OwnFormForeignRecord(w)));
        cases[$"POST {DefinitionsRoot}/{{id:guid}}/records/{{recordid:guid}}/navigation"] = Foreign(
            w => As(ForeignRecord(w) + "/navigation", new { }), w => As(OwnFormForeignRecord(w) + "/navigation", new { }));
        cases[$"POST {DefinitionsRoot}/{{id:guid}}/records/export"] = Foreign(w => As(Form(w) + "/records/export", new { }));
        cases[$"POST {DefinitionsRoot}/{{id:guid}}/records/dashboard"] = Foreign(w => As(Form(w) + "/records/dashboard", new { }));
        cases[$"GET {DefinitionsRoot}/{{id:guid}}/dashboard-settings"] = Foreign(w => As(Form(w) + "/dashboard-settings"));
        cases[$"PUT {DefinitionsRoot}/{{id:guid}}/dashboard-settings"] = Foreign(w => As(Form(w) + "/dashboard-settings",
            new { hiddenCards = new[] { "received" }, countBy = new Dictionary<string, string>() }));

        foreach (var pending in new[]
        {
            $"GET {FormsRoot}/{{id:guid}}/used-by",
            $"GET {DefinitionsRoot}/{{id:guid}}",
            $"PUT {DefinitionsRoot}/{{id:guid}}/draft",
            $"POST {DefinitionsRoot}/{{id:guid}}/publication-checks",
            $"POST {DefinitionsRoot}/{{id:guid}}/publications",
            $"GET {DefinitionsRoot}/{{id:guid}}/publications/{{publicationid:guid}}",
            $"POST {DefinitionsRoot}/{{id:guid}}/publications/{{publicationid:guid}}/check",
            $"POST {DefinitionsRoot}/{{id:guid}}/publications/{{publicationid:guid}}/resolution",
            $"POST {DefinitionsRoot}/{{id:guid}}/publications/{{publicationid:guid}}/discard",
            $"GET {DefinitionsRoot}/{{id:guid}}/versions/{{versionid:guid}}/preview",
        })
            cases[pending] = Shared(FormsPending);

        foreach (var pending in new[]
        {
            $"PUT {PersonDataRoot}/{{id:guid}}",
            $"GET {PersonDataRoot}/{{id:guid}}/options",
            $"GET {PersonDataRoot}/members/{{memberid:guid}}",
            $"PUT {PersonDataRoot}/members/{{memberid:guid}}",
        })
            cases[pending] = Shared(PersonDataPending);
    }

    static partial void AddFormsSeed(List<Func<World, Task>> seeds) => seeds.Add(SeedFormsAsync);

    private static async Task SeedFormsAsync(World world)
    {
        await FormsTestData.EnableAsync(world.Factory, world.OrganizationA);
        await FormsTestData.EnableAsync(world.Factory, world.OrganizationB);
        world.Own["forms.catalog"] = (await FormsTestData.CreateManualAsync(world.Factory, world.OrganizationA, "Matriz propia",
            ("A", "Matriz propia"))).Id;
        world.Foreign["forms.catalog"] = (await FormsTestData.CreateManualAsync(world.Factory, world.OrganizationB, world.OrganizationMark,
            ("B", "Matriz ajena"))).Id;
        world.OpenDoors.Add((Caller.Business, $"{FormsRoot}/{world.A("forms.catalog")}"));
        world.SeededTables.AddRange(["tenant.FormCatalogs", "tenant.FormCatalogItems"]);

        // Un formulario publicado con una respuesta en cada lado; los de B llevan la marca en el nombre y en el valor.
        var own = await FormsTestData.SeedPublishedFormAsync(world.Factory, world.OrganizationA, world.OwnerA.UserId, "Matriz propia",
            "MAT", records: 1, FormsRecordsStartUtc);
        var foreign = await FormsTestData.SeedPublishedFormAsync(world.Factory, world.OrganizationB, world.OwnerB.UserId,
            world.OrganizationMark, "AJE", records: 1, FormsRecordsStartUtc, text: world.OrganizationMark);
        (world.Own["forms.definition"], world.Own["forms.record"]) = (own.FormId, own.RecordIds[0]);
        (world.Foreign["forms.definition"], world.Foreign["forms.record"]) = (foreign.FormId, foreign.RecordIds[0]);
        world.OpenDoors.AddRange([
            (Caller.Business, $"{DefinitionsRoot}/{own.FormId}/records/columns"),
            (Caller.Business, $"{DefinitionsRoot}/{own.FormId}/records/{own.RecordIds[0]}"),
        ]);
        world.SeededTables.AddRange(["tenant.FormDefinitions", "tenant.FormVersions", "tenant.FormRecords", "tenant.FormRecordValues"]);
    }

    /// <summary>Lo pegado, como lo manda el front: un CSV con sus encabezados, la versión y, al aplicar, el SHA-256 de la revisión.</summary>
    private static MultipartFormDataContent ImportForm(string? sha256)
    {
        var form = new MultipartFormDataContent
        {
            { new ByteArrayContent("\"Code\",\"Text\"\r\n\"Z\",\"Matriz\"\r\n"u8.ToArray()), "file", "pasted-rows.csv" },
            { new StringContent("Append"), "mode" },
            { new StringContent("1"), "version" },
        };
        if (sha256 is not null) form.Add(new StringContent(sha256), "sha256");
        return form;
    }
}

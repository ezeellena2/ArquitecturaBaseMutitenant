using System.Globalization;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Tenancy;

/// <summary>
/// La parte de Formularios en la matriz (E12): el catálogo de otra organización responde 404 en cada ruta con id, igual que uno
/// inventado, sin datos ni efectos; la revisión y aplicar una importación también, con el archivo que mandaría el front. Las
/// respuestas (E15, B11): el formulario de otra organización responde 404 en cada ruta, con el cuerpo que mandaría el front, y su
/// respuesta también, aun bajo un formulario propio, igual que una inventada. Los datos de las personas (E16, B12): el dato y la
/// persona de otra organización responden 404 en cada ruta con id, sin tocar sus valores. El ciclo de vida (E17, B12): el formulario
/// de otra organización responde 404 al leer lo de los diálogos, darlo de baja, borrarlo, proponer su copia y copiarlo, sin darlo de
/// baja, borrarlo ni copiarlo.
/// </summary>
public sealed partial class RouteIsolationMatrixTests
{
    private const string FormsRoot = "/api/organization/forms/catalogs";
    private const string DefinitionsRoot = "/api/organization/forms";
    private const string PersonDataRoot = "/api/organization/forms/person-data";
    private static readonly DateTime FormsRecordsStartUtc = new(2026, 11, 2, 13, 0, 0, DateTimeKind.Utc);

    static partial void AddFormsCases(Dictionary<string, RouteCase> cases)
    {
        AddOwnRecordCases(cases);
        AddWorkflowPlaceholderCases(cases);
        AddFormAssistantCases(cases);
        AddDocumentCases(cases);
        AddFolderCases(cases);
        foreach (var route in new[]
        {
            "GET /api/platform/forms/templates/{id:guid}", "GET /api/platform/forms/templates/{id:guid}/versions",
            "PUT /api/platform/forms/templates/{id:guid}/draft", "POST /api/platform/forms/templates/{id:guid}/publication-checks",
            "POST /api/platform/forms/templates/{id:guid}/publish", "POST /api/platform/forms/templates/{id:guid}/retire",
            "PUT /api/platform/forms/template-categories/{id:guid}", "POST /api/platform/forms/template-categories/{id:guid}/move",
            "DELETE /api/platform/forms/template-categories/{id:guid}",
        })
            cases[route] = Shared("Las plantillas y las categorías de la biblioteca son globales y exigen el permiso de Plataforma");
        foreach (var route in new[]
        {
            "GET /api/organization/forms/templates/{id:guid}", "GET /api/organization/forms/templates/{id:guid}/use-proposal",
            "POST /api/organization/forms/templates/{id:guid}/use",
        })
            cases[route] = Shared("La biblioteca comparte la versión publicada. FormTemplateLibraryVisibilityTests y FormTemplateUseTests comprueban que cada organización solo ve y modifica sus copias");

        static string ForeignPath(World w) => $"{FormsRoot}/{w.B("forms.catalog")}";
        static string PendingPath(World w) => $"{FormsRoot}/{w.B("forms.proposed-catalog")}";
        static uint PendingVersion(World w) => uint.Parse(w.ForeignText["forms.proposed-catalog.version"], CultureInfo.InvariantCulture);
        static Probe As(string path, object? body = null) => new(Caller.Business, path, body);

        cases[$"GET {FormsRoot}/{{id:guid}}"] = Foreign(w => As(ForeignPath(w)));
        cases[$"PUT {FormsRoot}/{{id:guid}}"] = Foreign(
            w => As(ForeignPath(w), new { name = "Matriz", isActive = true, version = 1 }),
            w => As(PendingPath(w), new { name = "Matriz revisada", isActive = false, version = PendingVersion(w) }));
        cases[$"DELETE {FormsRoot}/{{id:guid}}"] = Foreign(w => As($"{PendingPath(w)}?version={PendingVersion(w)}"));
        cases[$"POST {FormsRoot}/{{id:guid}}/approval"] = Foreign(w => As(PendingPath(w) + "/approval", new { version = PendingVersion(w) }));
        cases[$"GET {FormsRoot}/{{id:guid}}/items"] = Foreign(w => As(ForeignPath(w) + "/items"));
        cases[$"POST {FormsRoot}/{{id:guid}}/imports/previews"] = Foreign(w => As(ForeignPath(w) + "/imports/previews", ImportForm(null)));
        cases[$"POST {FormsRoot}/{{id:guid}}/imports"] = Foreign(w => As(ForeignPath(w) + "/imports", ImportForm(new string('0', 64))));
        cases[$"GET {FormsRoot}/{{id:guid}}/export"] = Foreign(w => As(ForeignPath(w) + "/export"));
        // «Como si lo recibiera» y el máximo (E16, B9): el catálogo ajeno, sin filtros que decidan antes.
        cases[$"POST {FormsRoot}/{{id:guid}}/offer-previews"] = Foreign(w => As(ForeignPath(w) + "/offer-previews", new { multiple = false }));
        cases[$"POST {FormsRoot}/{{id:guid}}/offer-maximums"] = Foreign(w => As(ForeignPath(w) + "/offer-maximums", new { multiple = false }));

        // Las respuestas (E15): el formulario ajeno, y la respuesta ajena bajo el formulario ajeno y bajo uno propio.
        static string Form(World w) => $"{DefinitionsRoot}/{w.B("forms.definition")}";
        cases[$"GET {DefinitionsRoot}/{{id:guid}}/entry"] = Foreign(w => As(Form(w) + "/entry"));
        cases[$"GET {DefinitionsRoot}/{{id:guid}}/entry/questions/{{fieldid:guid}}/options"] = Foreign(
            w => As($"{Form(w)}/entry/questions/{w.B("forms.entry-field")}/options"));
        cases[$"POST {DefinitionsRoot}/{{id:guid}}/records"] = Foreign(w => As(Form(w) + "/records",
            new MultipartFormDataContent
            {
                { new StringContent(Guid.NewGuid().ToString("D")), "versionId" },
                { new StringContent("[]"), "answers" },
            }));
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
        foreach (var variant in new[] { "content", "thumbnail" })
            cases[$"GET {DefinitionsRoot}/{{id:guid}}/records/{{recordid:guid}}/files/{{fileid:guid}}/{variant}"] = Foreign(
                w => As($"{ForeignRecord(w)}/files/{w.B("forms.record-file")}/{variant}"),
                w => As($"{DefinitionsRoot}/{w.A("forms.definition")}/records/{w.A("forms.record")}/files/{w.B("forms.record-file")}/{variant}"));
        cases[$"POST {DefinitionsRoot}/{{id:guid}}/records/{{recordid:guid}}/navigation"] = Foreign(
            w => As(ForeignRecord(w) + "/navigation", new { }), w => As(OwnFormForeignRecord(w) + "/navigation", new { }));
        cases[$"POST {DefinitionsRoot}/{{id:guid}}/records/export"] = Foreign(w => As(Form(w) + "/records/export", new { }));
        cases[$"POST {DefinitionsRoot}/{{id:guid}}/records/dashboard"] = Foreign(w => As(Form(w) + "/records/dashboard", new { }));
        cases[$"GET {DefinitionsRoot}/{{id:guid}}/dashboard-settings"] = Foreign(w => As(Form(w) + "/dashboard-settings"));
        cases[$"PUT {DefinitionsRoot}/{{id:guid}}/dashboard-settings"] = Foreign(w => As(Form(w) + "/dashboard-settings",
            new { hiddenCards = new[] { "received" }, countBy = new Dictionary<string, string>() }));

        // El ciclo de vida (E17): el formulario ajeno, con lo que mandaría el front.
        cases[$"GET {DefinitionsRoot}/{{id:guid}}/lifecycle"] = Foreign(w => As(Form(w) + "/lifecycle"));
        cases[$"POST {DefinitionsRoot}/{{id:guid}}/deactivation"] = Foreign(w => As(Form(w) + "/deactivation"));
        cases[$"DELETE {DefinitionsRoot}/{{id:guid}}"] = Foreign(w => As(Form(w) + "?version=1"));
        cases[$"GET {DefinitionsRoot}/{{id:guid}}/copy-proposal"] = Foreign(w => As(Form(w) + "/copy-proposal"));
        cases[$"POST {DefinitionsRoot}/{{id:guid}}/copies"] = Foreign(w => As(Form(w) + "/copies", new { name = "Matriz copia", prefix = "MCO" }));

        static string OwnForm(World w) => $"{DefinitionsRoot}/{w.A("forms.definition")}";
        cases[$"GET {FormsRoot}/{{id:guid}}/used-by"] = Foreign(w => As(ForeignPath(w) + "/used-by"));
        cases[$"GET {FormsRoot}/{{id:guid}}/deletion"] = Foreign(w => As(ForeignPath(w) + "/deletion"));
        cases[$"DELETE {FormsRoot}/{{id:guid}}/deletion"] = Foreign(
            w => As($"{FormsRoot}/{w.B("forms.unused-catalog")}/deletion?version={w.ForeignText["forms.unused-catalog.version"]}"));
        cases[$"GET {DefinitionsRoot}/{{id:guid}}"] = Foreign(w => As(Form(w)));
        cases[$"PUT {DefinitionsRoot}/{{id:guid}}/draft"] = Foreign(w => As(Form(w) + "/draft", new
        {
            name = "Matriz",
            prefix = "MAT",
            audience = nameof(FormAudience.Both),
            submitLabel = "Enviar",
            questions = Array.Empty<object>(),
            titles = Array.Empty<object>(),
            version = 1,
        }));
        cases[$"POST {DefinitionsRoot}/{{id:guid}}/publication-checks"] = Foreign(w => As(Form(w) + "/publication-checks"));
        cases[$"POST {DefinitionsRoot}/{{id:guid}}/publications"] = Foreign(w => As(Form(w) + "/publications",
            new { contentHash = new string('0', 64) }));
        cases[$"GET {DefinitionsRoot}/{{id:guid}}/publications/{{publicationid:guid}}"] = Foreign(
            w => As($"{Form(w)}/publications/{w.B("forms.publication")}"),
            w => As($"{OwnForm(w)}/publications/{w.B("forms.publication")}"));
        cases[$"POST {DefinitionsRoot}/{{id:guid}}/publications/{{publicationid:guid}}/check"] = Foreign(
            w => As($"{Form(w)}/publications/{w.B("forms.publication")}/check"),
            w => As($"{OwnForm(w)}/publications/{w.B("forms.publication")}/check"));
        cases[$"POST {DefinitionsRoot}/{{id:guid}}/publications/{{publicationid:guid}}/resolution"] = Foreign(
            w => As($"{Form(w)}/publications/{w.B("forms.publication")}/resolution",
                new { outcome = nameof(FormPublicationResolutionOutcome.Published) }),
            w => As($"{OwnForm(w)}/publications/{w.B("forms.publication")}/resolution",
                new { outcome = nameof(FormPublicationResolutionOutcome.Published) }));
        cases[$"POST {DefinitionsRoot}/{{id:guid}}/publications/{{publicationid:guid}}/discard"] = Foreign(
            w => As($"{Form(w)}/publications/{w.B("forms.publication")}/discard"),
            w => As($"{OwnForm(w)}/publications/{w.B("forms.publication")}/discard"));
        cases[$"GET {DefinitionsRoot}/{{id:guid}}/versions/{{versionid:guid}}/preview"] = Foreign(
            w => As($"{Form(w)}/versions/{w.B("forms.version")}/preview"),
            w => As($"{OwnForm(w)}/versions/{w.B("forms.version")}/preview"));

        // Los datos de las personas (E16): el dato ajeno y la persona ajena, con el cuerpo que mandaría el front.
        static string ForeignData(World w) => $"{PersonDataRoot}/{w.B("forms.person-data")}";
        static string ForeignMember(World w) => $"{PersonDataRoot}/members/{w.B("member")}";
        cases[$"PUT {PersonDataRoot}/{{id:guid}}"] = Foreign(w => As(ForeignData(w),
            new { name = "Matriz", type = "Catalog", catalogId = w.A("forms.catalog"), isActive = true, version = 1 }));
        cases[$"GET {PersonDataRoot}/{{id:guid}}/options"] = Foreign(w => As(ForeignData(w) + "/options"));
        cases[$"GET {PersonDataRoot}/members/{{memberid:guid}}"] = Foreign(w => As(ForeignMember(w)));
        cases[$"PUT {PersonDataRoot}/members/{{memberid:guid}}"] = Foreign(w => As(ForeignMember(w),
            new { values = new Dictionary<Guid, string?> { [w.A("forms.person-data")] = null }, version = (uint?)null }));
    }

    private static void AddWorkflowPlaceholderCases(Dictionary<string, RouteCase> cases)
    {
        // E21 (D5 de KAN-274): las reglas, el diseño del PDF, las aprobaciones, la corrección y la anulación ya leen y escriben por
        // sus servicios. El formulario ajeno responde 404 igual que uno inventado, y la respuesta ajena también bajo el formulario
        // propio, sin tocar sus reglas, su diseño ni sus versiones (la foto de los datos ajenos de la matriz).
        const string form = DefinitionsRoot + "/{id:guid}";
        static Probe As(string path, object? body = null) => new(Caller.Business, path, body);
        static string ForeignForm(World w) => $"{DefinitionsRoot}/{w.B("forms.definition")}";
        static object Design() => new
        {
            name = "Matriz",
            style = "Classic",
            color = (string?)null,
            includeOrganizationHeader = true,
            sections = new[] { new { title = (string?)null, fieldIds = Array.Empty<Guid>() } },
            includePhotos = false,
            includeApprover = false,
            signatures = Array.Empty<string>(),
            footer = (string?)null,
        };
        cases[$"GET {form}/rules"] = Foreign(w => As(ForeignForm(w) + "/rules"));
        cases[$"PUT {form}/rules"] = Foreign(w => As(ForeignForm(w) + "/rules", new { revision = 0, rules = Array.Empty<object>() }));
        cases[$"GET {form}/rules/revisions"] = Foreign(w => As(ForeignForm(w) + "/rules/revisions"));
        cases[$"GET {form}/rules/revisions/{{revision:int}}"] = Foreign(w => As(ForeignForm(w) + "/rules/revisions/1"));
        foreach (var option in new[] { "roles", "members", "templates" })
            cases[$"GET {form}/rules/options/{option}"] = Foreign(w => As($"{ForeignForm(w)}/rules/options/{option}"));
        cases[$"GET {form}/rules/questions/{{fieldid:guid}}/options"] = Foreign(
            w => As($"{ForeignForm(w)}/rules/questions/{w.B("forms.choice")}/options"),
            w => As($"{DefinitionsRoot}/{w.A("forms.definition")}/rules/questions/{w.B("forms.choice")}/options"));
        cases[$"GET {form}/pdf-design"] = Foreign(w => As(ForeignForm(w) + "/pdf-design"));
        cases[$"PUT {form}/pdf-design"] = Foreign(w => As(ForeignForm(w) + "/pdf-design", new { revision = 0, design = Design() }));
        cases[$"POST {form}/pdf-design/preview"] = Foreign(w => As(ForeignForm(w) + "/pdf-design/preview", new { design = Design() }));
        cases[$"GET {form}/approvals"] = Foreign(w => As(ForeignForm(w) + "/approvals"));
        foreach (var suffix in new[] { "", "/continuation" })
            cases[$"GET {form}/approvals/{{taskid:guid}}{suffix}"] = Foreign(
                w => As($"{ForeignForm(w)}/approvals/{w.B("forms.approval")}{suffix}"),
                w => As($"{DefinitionsRoot}/{w.A("forms.definition")}/approvals/{w.B("forms.approval")}{suffix}"));
        cases[$"POST {form}/records/{{recordid:guid}}/decision"] = ForeignRecordCase("records", "/decision",
            () => new { decision = "Approve", reason = (string?)null, version = 1 });
        foreach (var scope in new[] { "records", "own-records" })
        {
            cases[$"GET {form}/{scope}/{{recordid:guid}}/correction"] = ForeignRecordCase(scope, "/correction");
            cases[$"GET {form}/{scope}/{{recordid:guid}}/correction/questions/{{fieldid:guid}}/options"] = Foreign(
                w => As($"{ForeignForm(w)}/{scope}/{w.B("forms.record")}/correction/questions/{w.B("forms.choice")}/options"),
                w => As($"{DefinitionsRoot}/{w.A("forms.definition")}/{scope}/{w.B("forms.record")}/correction/questions/{w.B("forms.choice")}/options"),
                w => As($"{DefinitionsRoot}/{w.A("forms.definition")}/{scope}/{w.A("forms.record")}/correction/questions/{w.B("forms.choice")}/options"));
            cases[$"POST {form}/{scope}/{{recordid:guid}}/corrections"] = ForeignRecordCase(scope, "/corrections", () => new MultipartFormDataContent
            {
                { new StringContent(Guid.NewGuid().ToString("D")), "versionId" },
                { new StringContent("1"), "version" },
                { new StringContent("[]"), "answers" },
                { new StringContent("Matriz"), "reason" },
            });
            cases[$"POST {form}/{scope}/{{recordid:guid}}/void"] = ForeignRecordCase(scope, "/void", () => new { reason = "Matriz", version = 1 });
            cases[$"GET {form}/{scope}/{{recordid:guid}}/pdf"] = ForeignRecordCase(scope, "/pdf");
            cases[$"GET {form}/{scope}/{{recordid:guid}}/history"] = ForeignRecordCase(scope, "/history");
        }

        // La respuesta ajena bajo su formulario y bajo el propio.
        static RouteCase ForeignRecordCase(string scope, string suffix, Func<object>? body = null) => Foreign(
            w => As($"{ForeignForm(w)}/{scope}/{w.B("forms.record")}{suffix}", body?.Invoke()),
            w => As($"{DefinitionsRoot}/{w.A("forms.definition")}/{scope}/{w.B("forms.record")}{suffix}", body?.Invoke()));

        static string OwnRecord(World w) => $"{DefinitionsRoot}/{w.A("forms.definition")}/records/{w.A("forms.record")}";
        static string ForeignRecord(World w) => $"{DefinitionsRoot}/{w.B("forms.definition")}/records/{w.B("forms.record")}";
        static Probe Retry(string path) => new(Caller.Business, path, new { version = 1 });
        cases[$"GET {DefinitionsRoot}/{{id:guid}}/records/{{recordid:guid}}/workflow"] = Foreign(
            w => new Probe(Caller.Business, ForeignRecord(w) + "/workflow"),
            w => new Probe(Caller.Business, $"{DefinitionsRoot}/{w.A("forms.definition")}/records/{w.B("forms.record")}/workflow"));
        const string execution = DefinitionsRoot + "/{id:guid}/records/{recordid:guid}/executions/{executionid:guid}";
        cases[$"POST {execution}/retry"] = Foreign(w => Retry($"{OwnRecord(w)}/executions/{w.B("forms.execution")}/retry"));
        cases[$"POST {execution}/recipients/{{recipientid:guid}}/retry"] = Foreign(
            w => Retry($"{OwnRecord(w)}/executions/{w.A("forms.execution")}/recipients/{w.B("forms.recipient")}/retry"));
    }

    private static void AddOwnRecordCases(Dictionary<string, RouteCase> cases)
    {
        const string routes = DefinitionsRoot + "/{id:guid}/own-records";
        static string Own(World world) => $"{DefinitionsRoot}/{world.A("forms.definition")}/own-records";
        static string Other(World world) => $"{DefinitionsRoot}/{world.B("forms.definition")}/own-records";
        static string Record(World world) => $"/{world.B("forms.record")}";
        static Probe As(string path, object? body = null) => new(Caller.Business, path, body);

        cases[$"GET {routes}/columns"] = Foreign(world => As(Other(world) + "/columns"));
        cases[$"POST {routes}/search"] = Foreign(world => As(Other(world) + "/search", new { }));
        cases[$"POST {routes}/facets"] = Foreign(world => As(Other(world) + "/facets", new { dimensions = new[] { "company" } }));
        cases[$"POST {routes}/facet-options"] = Foreign(world => As(Other(world) + "/facet-options", new { dimension = "company" }));
        cases[$"GET {routes}/{{recordid:guid}}"] = Foreign(world => As(Other(world) + Record(world)),
            world => As(Own(world) + Record(world)));
        cases[$"POST {routes}/{{recordid:guid}}/navigation"] = Foreign(
            world => As(Other(world) + Record(world) + "/navigation", new { }),
            world => As(Own(world) + Record(world) + "/navigation", new { }));
        foreach (var variant in new[] { "content", "thumbnail" })
        {
            cases[$"GET {routes}/{{recordid:guid}}/files/{{fileid:guid}}/{variant}"] = Foreign(
                world => As($"{Other(world)}{Record(world)}/files/{world.B("forms.record-file")}/{variant}"),
                world => As($"{Own(world)}/{world.A("forms.record")}/files/{world.B("forms.record-file")}/{variant}"));
        }
    }

    static partial void AddFormsSeed(List<Func<World, Task>> seeds) => seeds.Add(SeedFormsAsync);


    private static async Task SeedMissingTopicAsync(World world, FormMissingTopic missing)
    {
        using var scope = world.Factory.Services.CreateScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(world.OrganizationB);
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            services.GetRequiredService<ApplicationDbContext>().Add(missing);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess);
    }


    private static void AddFormAssistantCases(Dictionary<string, RouteCase> cases)
    {
        static string ForeignForm(World world) => $"{DefinitionsRoot}/{world.B("forms.definition")}";
        static string OwnForm(World world) => $"{DefinitionsRoot}/{world.A("forms.definition")}";
        const string suggestions = "/suggestions";
        foreach (var suffix in new[] { "", "/revisions", "/options/forms" })
            cases[$"GET {DefinitionsRoot}/{{id:guid}}{suggestions}{suffix}"] =
                Foreign(world => new(Caller.Business, ForeignForm(world) + suggestions + suffix));
        cases[$"GET {DefinitionsRoot}/{{id:guid}}{suggestions}/revisions/{{revision:int}}"] =
            Foreign(world => new(Caller.Business, ForeignForm(world) + suggestions + "/revisions/1"));
        cases[$"PUT {DefinitionsRoot}/{{id:guid}}{suggestions}"] = Foreign(world => new(Caller.Business,
            ForeignForm(world) + suggestions, new { revision = 0, suggestions = Array.Empty<object>() }));
        cases[$"GET {DefinitionsRoot}/{{id:guid}}{suggestions}/options/forms/{{destinationid:guid}}/questions"] = Foreign(
            world => new(Caller.Business, $"{ForeignForm(world)}{suggestions}/options/forms/{world.A("forms.definition")}/questions"),
            world => new(Caller.Business, $"{OwnForm(world)}{suggestions}/options/forms/{world.B("forms.definition")}/questions"));
        cases[$"GET {DefinitionsRoot}/{{id:guid}}{suggestions}/options/questions/{{fieldid:guid}}/options"] = Foreign(
            world => new(Caller.Business, $"{ForeignForm(world)}{suggestions}/options/questions/{world.B("forms.entry-field")}/options"),
            world => new(Caller.Business, $"{OwnForm(world)}{suggestions}/options/questions/{world.B("forms.entry-field")}/options"));
        cases[$"POST {DefinitionsRoot}/{{id:guid}}/rules/proposals"] = Foreign(world => new(Caller.Business,
            ForeignForm(world) + "/rules/proposals", new { text = "Pedí aprobación para la revisión" }));
        foreach (var action in new[] { "dismiss", "review" })
            cases[$"POST {DefinitionsRoot}/missing/{{id:guid}}/{action}"] = Foreign(world => new(Caller.Business,
                $"{DefinitionsRoot}/missing/{world.B("forms.missing-topic")}/{action}", new { version = 1 }));
    }

    private static async Task SeedPendingCatalogAsync(World world)
    {
        using var scope = world.Factory.Services.CreateScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(world.OrganizationB);
        var nowUtc = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var catalog = FormCatalog.CreateManual(world.OrganizationMark + " propuesta", null, FormCatalogValueType.Text,
            new(world.OwnerB.UserId, FormCatalogProposalChannel.Home, nowUtc));
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            services.GetRequiredService<ApplicationDbContext>().Add(catalog);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess);
        world.Foreign["forms.proposed-catalog"] = catalog.Id;
        world.ForeignText["forms.proposed-catalog.version"] = catalog.Version.ToString(CultureInfo.InvariantCulture);
    }

    private static async Task SeedFormsAsync(World world)
    {
        await FormsTestData.EnableAsync(world.Factory, world.OrganizationA);
        await FormsTestData.EnableAsync(world.Factory, world.OrganizationB);
        world.Own["forms.catalog"] = (await FormsTestData.CreateManualAsync(world.Factory, world.OrganizationA, "Matriz propia",
            ("A", "Matriz propia"))).Id;
        world.Foreign["forms.catalog"] = (await FormsTestData.CreateManualAsync(world.Factory, world.OrganizationB, world.OrganizationMark,
            ("B", "Matriz ajena"))).Id;
        var unused = await FormsTestData.CreateManualAsync(world.Factory, world.OrganizationB, world.OrganizationMark + " sin uso",
            ("C", "Opción ajena"));
        world.Foreign["forms.unused-catalog"] = unused.Id;
        world.ForeignText["forms.unused-catalog.version"] = unused.Version.ToString(CultureInfo.InvariantCulture);
        world.OpenDoors.Add((Caller.Business, $"{FormsRoot}/{world.A("forms.catalog")}"));
        world.SeededTables.AddRange(["tenant.FormCatalogs", "tenant.FormCatalogItems"]);
        await SeedPendingCatalogAsync(world);

        // Un formulario publicado con una respuesta en cada lado; los de B llevan la marca en el nombre y en el valor.
        var own = await FormsTestData.SeedPublishedFormAsync(world.Factory, world.OrganizationA, world.OwnerA.UserId, "Matriz propia",
            "MAT", records: 1, FormsRecordsStartUtc, optionCatalogId: world.A("forms.catalog"));
        var foreign = await FormsTestData.SeedPublishedFormAsync(world.Factory, world.OrganizationB, world.OwnerB.UserId,
            world.OrganizationMark, "AJE", records: 1, FormsRecordsStartUtc, text: world.OrganizationMark, optionCatalogId: world.B("forms.catalog"));
        (world.Own["forms.definition"], world.Own["forms.record"]) = (own.FormId, own.RecordIds[0]);
        (world.Foreign["forms.definition"], world.Foreign["forms.record"]) = (foreign.FormId, foreign.RecordIds[0]);
        (world.Own["forms.execution"], world.Own["forms.recipient"]) = await SeedWorkflowAsync(world, world.OrganizationA,
            world.OwnerA.UserId, own.FormId, own.RecordIds[0]);
        (world.Foreign["forms.execution"], world.Foreign["forms.recipient"]) = await SeedWorkflowAsync(world, world.OrganizationB,
            world.OwnerB.UserId, foreign.FormId, foreign.RecordIds[0]);
        world.Foreign["forms.entry-field"] = foreign.FieldId;
        await SeedForeignApprovalAsync(world, foreign.FormId, foreign.RecordIds[0]);
        await SeedDocumentCasesAsync(world);
        await SeedFolderCasesAsync(world);

        var missing = new FormMissingTopic(world.OrganizationMark, "Un formulario que falta en la organización B", FormsRecordsStartUtc);
        await SeedMissingTopicAsync(world, missing);
        world.Foreign["forms.missing-topic"] = missing.Id;
        world.SeededTables.Add("tenant.FormMissingTopics");
        var ownFile = await SeedFormRecordFileAsync(world, world.OrganizationA, own.RecordIds[0], own.FieldId);
        world.Foreign["forms.record-file"] = await SeedFormRecordFileAsync(world, world.OrganizationB, foreign.RecordIds[0], foreign.FieldId);
        using (var scope = world.Factory.Services.CreateScope())
        {
            using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(world.OrganizationB);
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            world.Foreign["forms.version"] = await db.Set<FormVersion>().AsNoTracking()
                .Where(row => row.DefinitionId == foreign.FormId).Select(row => row.Id).SingleAsync(Ct);
            world.Foreign["forms.publication"] = await db.Set<FormPublication>().AsNoTracking()
                .Where(row => row.DefinitionId == foreign.FormId).Select(row => row.Id).SingleAsync(Ct);
        }
        world.OpenDoors.AddRange([
            (Caller.Business, $"{DefinitionsRoot}/{own.FormId}/records/columns"),
            (Caller.Business, $"{DefinitionsRoot}/{own.FormId}/records/{own.RecordIds[0]}"),
            (Caller.Business, $"{DefinitionsRoot}/{own.FormId}/records/{own.RecordIds[0]}/files/{ownFile}/content"),
            (Caller.Business, $"{DefinitionsRoot}/{own.FormId}/records/{own.RecordIds[0]}/workflow"),
        ]);
        world.SeededTables.AddRange(["tenant.FormDefinitions", "tenant.FormDefinitionStates", "tenant.FormVersions",
            "tenant.FormPublications", "tenant.FormRecords", "tenant.FormRecordValues", "tenant.FormRecordFiles",
            "tenant.FormRuleSets", "tenant.FormActionExecutions", "tenant.FormActionRecipients", "tenant.FormApprovalTasks"]);

        // Un dato de catálogo en cada lado, y en B, los valores de su persona con la marca.
        world.Own["forms.person-data"] = await PersonDataAsync(world, world.OrganizationA, world.OwnerA.UserId, world.A("forms.catalog"),
            world.A("member"), "Propio");
        world.Foreign["forms.person-data"] = await PersonDataAsync(world, world.OrganizationB, world.OwnerB.UserId,
            world.Foreign["forms.catalog"], world.Foreign["member"], world.OrganizationMark);
        world.OpenDoors.AddRange([
            (Caller.Business, $"{PersonDataRoot}/{world.A("forms.person-data")}/options"),
            (Caller.Business, $"{PersonDataRoot}/members/{world.A("member")}"),
        ]);
        world.SeededTables.AddRange(["tenant.FormPersonDataDefinitions", "tenant.FormPersonDataValues"]);
    }

    private static async Task SeedForeignApprovalAsync(World world, Guid formId, Guid recordId)
    {
        await using var scope = world.Factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(world.OrganizationB);
        var db = services.GetRequiredService<ApplicationDbContext>();
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            var member = await db.Set<Member>().SingleAsync(row => row.UserId == world.OwnerB.UserId, ct);
            var role = Role.Create("Aprobación de la matriz", null, RoleScope.Organization, null, [Permissions.Forms.ApprovalsDecide]).Value;
            var record = await db.Set<FormRecord>().SingleAsync(row => row.Id == recordId, ct);
            var version = await db.Set<FormVersion>().SingleAsync(row => row.DefinitionId == formId, ct);
            world.Foreign["forms.choice"] = FormDraft.QuestionsFromJson(version.QuestionsJson).Single(q => q.Type == FormQuestionType.Choice).FieldId;
            var task = FormApprovalTask.Create(formId, recordId, role.Id, FormsRecordsStartUtc, true, true);
            record.RequestApproval();
            db.AddRange(role, RoleAssignment.Assign(member.Id, role.Id, role.Scope, null, null).Value, task);
            world.Foreign["forms.approval"] = task.Id;
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess);
        var path = $"{DefinitionsRoot}/{formId}/approvals/{world.B("forms.approval")}";
        foreach (var suffix in new[] { "", "/continuation" })
            Assert.Equal(System.Net.HttpStatusCode.OK, (await SendAsync(world.ForeignClients[Caller.Business], "GET", path + suffix, null)).Status);
    }

    private static async Task<(Guid Execution, Guid Recipient)> SeedWorkflowAsync(World world, Guid tenantId, Guid userId,
        Guid formId, Guid recordId)
    {
        await using var scope = world.Factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var revision = FormRuleSet.Seal(formId, 1, [new FormRule(FormRuleEvent.Received, [],
            [new FormRuleAction(FormRuleActionKind.NotifySubmitter)])], userId, FormsRecordsStartUtc);
        var rule = Assert.Single(revision.ReadRules());
        var execution = FormActionExecution.Create(formId, recordId, revision.Id, rule, Assert.Single(rule.Actions), 0, FormsRecordsStartUtc, null);
        var recipient = FormActionRecipient.Create(execution.Id, FormActionRecipientKind.Member, FormActionRecipientChannel.WhatsApp, userId, null);
        execution.Complete();
        recipient.UpdateDelivery(FormActionRecipientState.Failed, "SendFailed");
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            var db = services.GetRequiredService<ApplicationDbContext>();
            var record = await db.Set<FormRecord>().SingleAsync(row => row.Id == recordId, ct);
            record.SealRules(revision.Id);
            db.AddRange(revision, execution, recipient);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess);
        return (execution.Id, recipient.Id);
    }

    private static async Task<Guid> SeedFormRecordFileAsync(World world, Guid tenantId, Guid recordId, Guid fieldId)
    {
        await using var scope = world.Factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var db = services.GetRequiredService<ApplicationDbContext>();
        return await ContractExamplePhoto.StoreAsync(services, StructuredAnswerRules.RecordFileUse, "archivo.png",
            id => db.Add(FormRecordFile.Create(recordId, fieldId, 0, id)), Ct);
    }

    /// <summary>El dato «Zona» de la fuente del catálogo, y un dato de texto que la persona tiene con <paramref name="text"/>.</summary>
    private static async Task<Guid> PersonDataAsync(World world, Guid tenantId, Guid userId, Guid catalogId, Guid memberId, string text)
    {
        var zone = await FormsTestData.PersonDataAsync(world.Factory, tenantId, userId, service => service.CreateAsync(
            new CreateFormPersonDataRequest("Zona", null, FormPersonDataType.Catalog, catalogId), Ct));
        var file = await FormsTestData.PersonDataAsync(world.Factory, tenantId, userId, service => service.CreateAsync(
            new CreateFormPersonDataRequest("Legajo", null, FormPersonDataType.Text, null), Ct));
        await FormsTestData.PersonDataAsync(world.Factory, tenantId, userId, service => service.UpdateMemberAsync(
            new UpdateMemberPersonDataRequest(memberId, new Dictionary<Guid, string?> { [file.Id] = text }, null), Ct));
        return zone.Id;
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

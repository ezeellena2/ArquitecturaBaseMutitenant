using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

/// <summary>
/// Qué da cada permiso en las carpetas (E26, CM5), con un permiso por persona: menú, panel, adónde abre cada formulario, opciones, detalle
/// y escrituras. También lo que lee la base: el menú, una fila por carpeta, y el panel, los primeros de cada una con sus totales exactos.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed partial class FormFolderMenuTests(ApiFactory factory)
{
    private const string Folders = FormFolderTestData.Folders;
    private static readonly DateTime StartUtc = new(2026, 12, 20, 12, 0, 0, DateTimeKind.Utc);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Each_permission_alone_gets_only_its_menu_panel_options_and_writes()
    {
        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Permisos de carpetas");
        using var owner = client;
        var people = new Dictionary<string, Person>(StringComparer.Ordinal);
        foreach (var permission in new[]
        {
            Permissions.Forms.Manage, Permissions.Forms.Read, Permissions.Forms.RecordsRead, Permissions.Forms.RecordsCreate,
            Permissions.Forms.ApprovalsDecide, Permissions.Forms.CatalogsRead, Permissions.Forms.CatalogsManage, Permissions.Users.Read,
        })
            people[permission] = await PersonAsync(factory, tenantId, permission);
        var world = await SeedAsync(tenantId, ownerId, people[Permissions.Forms.ApprovalsDecide].MemberId);

        string[] every = ["Archivo", "Comercial", "Comercial / Clientes", "Comercial / Sin uso", "Listas", "Vacía"];
        // Los listados de quien ve formularios o respuestas traen también los dados de baja: su carpeta está en el filtro y no en el menú.
        string[] listed = ["Archivo", "Comercial", "Comercial / Clientes"];
        (string Permission, string[]? Menu, string[]? Panel, string[]? Options)[] expected =
        [
            (Permissions.Forms.Manage, ["Archivo", "Comercial", "Listas", "Vacía"], [.. AllOpenIn("Design"), "Sin uso: nada"], every),
            (Permissions.Forms.Read, ["Comercial"], AllOpenIn("Design"), listed),
            (Permissions.Forms.RecordsRead, ["Comercial"], AllOpenIn("Records"), listed),
            (Permissions.Forms.RecordsCreate, ["Comercial"],
                ["Comercial: Pedido en Entry y carga", "Clientes: Pedido en Entry y carga", "Clientes: Visita en Entry y carga"],
                ["Comercial", "Comercial / Clientes"]),
            (Permissions.Forms.ApprovalsDecide, ["Comercial"], ["Comercial: nada", "Clientes: Visita en Approvals"],
                ["Comercial", "Comercial / Clientes"]),
            (Permissions.Forms.CatalogsRead, null, null, ["Listas"]),
            (Permissions.Forms.CatalogsManage, null, null, every),
            (Permissions.Users.Read, null, null, null),
        ];
        foreach (var (permission, menu, panel, options) in expected)
        {
            var person = people[permission].Client;
            var menuBody = await ReadAsync(person, $"{Folders}/menu");
            AssertLines($"{permission}, menú", menu, menuBody is { } shown ? NamesOf(shown, "folders") : null);
            var panelBody = await ReadAsync(person, $"{Folders}/{world.RootId:D}/panel");
            AssertLines($"{permission}, panel", panel, panelBody is { } opened ? LinesOf(opened) : null);
            var optionsBody = await ReadAsync(person, $"{Folders}/options?pageSize=50");
            AssertLines($"{permission}, opciones", options, optionsBody is { } page ? LabelsOf(page) : null);
            if (menuBody is not { } allowed) continue;

            var manages = permission == Permissions.Forms.Manage;
            Assert.Equal(manages, allowed.GetProperty("canManageFolders").GetBoolean());
            // Una subcarpeta no se abre sola, y lo que no está en el menú tampoco se abre por su dirección.
            Guid[] hidden = manages ? [world.SubId] : [world.SubId, world.ArchiveId, world.ListsId, world.EmptyId];
            foreach (var folderId in hidden)
            {
                using var closed = await person.GetAsync($"{Folders}/{folderId:D}/panel", Ct);
                Assert.Equal(HttpStatusCode.NotFound, closed.StatusCode);
                Assert.Equal(FormFolderErrors.NotFoundCode, await CodeAsync(closed));
            }
        }

        await AssertGuardedRoutesAsync(people, world);
        Assert.Equal(every, LabelsOf((await ReadAsync(owner, $"{Folders}/options?pageSize=50"))!.Value));

        // Cuántos catálogos hay lo sabe solo quien además los ve.
        var lists = $"{Folders}/{world.ListsId:D}/panel";
        Assert.Equal(1, (await ReadAsync(owner, lists))!.Value.GetProperty("catalogCount").GetInt32());
        Assert.True(IsNull((await ReadAsync(people[Permissions.Forms.Manage].Client, lists))!.Value, "catalogCount"));

        // «Agregar formularios» muestra lo que está en la carpeta y los borradores: uno dado de baja no se ve en ninguna de las dos. Conserva su
        // lugar, y vuelve a aparecer si lo reactivan.
        Assert.Equal(["Borrador", "Encuesta", "Pedido 2027", "Visita"],
            NamesOf((await ReadAsync(owner, $"{Folders}/{world.ArchiveId:D}/forms?pageSize=50"))!.Value, "items"));

        await AssertSearchAsync(tenantId, world, people[Permissions.Forms.ApprovalsDecide]);
    }

    /// <summary>El ícono del Asistente relee la carpeta que se está mirando, que también puede ser una subcarpeta (E1a).</summary>
    [Fact]
    public async Task The_assistant_reads_a_subfolder_only_for_who_sees_it_in_the_panel_of_its_folder()
    {
        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Subcarpetas del Asistente");
        using var owner = client;
        var reader = await PersonAsync(factory, tenantId, Permissions.Forms.Read);
        var approver = await PersonAsync(factory, tenantId, Permissions.Forms.ApprovalsDecide);
        var world = await SeedAsync(tenantId, ownerId, approver.MemberId);
        var unused = await FormFolderTestData.InTenantAsync(factory, tenantId, db => db.Set<FormFolder>()
            .Where(folder => folder.Name == "Sin uso").Select(folder => folder.Id).SingleAsync(Ct));
        var (other, otherTenantId, _) = await FormsTestData.BusinessAsync(factory, "Subcarpetas ajenas");
        using var foreignOwner = other;
        var foreignRoot = FormFolderTestData.IdOf(await FormFolderTestData.CreateFolderAsync(foreignOwner, "Ajena"));
        var foreignSub = FormFolderTestData.IdOf(await FormFolderTestData.CreateFolderAsync(foreignOwner, "Ajena adentro", foreignRoot));
        Assert.NotEqual(tenantId, otherTenantId);

        var sub = await MenuAsync(reader.UserId, world.SubId);
        Assert.True(sub.IsSuccess, sub.IsFailure ? sub.Error.Code : "");
        var shown = Projection(sub.Value);
        Assert.Equal((world.SubId, "Clientes"), (shown.GetProperty("id").GetGuid(), shown.GetProperty("name").GetString()));
        Assert.Equal(JsonValueKind.Null, shown.GetProperty("catalogCount").ValueKind);
        Assert.Equal(2, shown.GetProperty("totalFormCount").GetInt32());
        Assert.Equal(["Pedido", "Visita"], NamesOf(shown.GetProperty("forms"), "items"));
        Assert.Empty(shown.GetProperty("subfolders").GetProperty("items").EnumerateArray());
        // Quien administra carpetas ve también la vacía.
        var empty = await MenuAsync(ownerId, unused);
        Assert.True(empty.IsSuccess, empty.IsFailure ? empty.Error.Code : "");
        Assert.Equal("Sin uso", Projection(empty.Value).GetProperty("name").GetString());

        foreach (var hidden in new[] { unused, foreignSub, foreignRoot, Guid.NewGuid() })
            Assert.Equal(FormFolderErrors.NotFoundCode, (await MenuAsync(reader.UserId, hidden)).Error.Code);

        Task<Result<CapabilityData>> MenuAsync(Guid userId, Guid folderId) =>
            AssistantReadAsync(tenantId, userId, "org_form_folder_menu", new { folderId });
    }

    [Fact]
    public async Task With_the_module_off_every_folder_route_answers_like_the_rest_and_changes_nothing()
    {
        using var client = FormsTestData.Client(factory);
        var account = await AccountJourney.RegisterAsync(factory, client, Ct);
        var tenantId = await OrganizationJourney.StageAsync(factory, account, "Carpetas apagadas " + Guid.NewGuid().ToString("N")[..8], Ct);
        await AccountJourney.AuthorizeAsync(client, "business", Ct, tenantId);
        var folder = FormFolder.Create(null, "Guardada").Value;
        await SaveAsync(tenantId, (db, _) =>
        {
            db.Add(folder);
            return Task.CompletedTask;
        });

        using var list = await client.GetAsync(FormsTestData.Forms, Ct);
        var expected = (list.StatusCode, Code: await CodeAsync(list));
        Assert.Equal(HttpStatusCode.NotFound, expected.StatusCode);
        var one = $"{Folders}/{folder.Id:D}";
        foreach (var (method, path, body) in new (HttpMethod, string, object?)[]
        {
            (HttpMethod.Get, $"{Folders}/menu", null),
            (HttpMethod.Get, $"{Folders}/options", null),
            (HttpMethod.Get, one, null),
            (HttpMethod.Get, $"{one}/panel", null),
            (HttpMethod.Get, $"{one}/forms", null),
            (HttpMethod.Post, Folders, new { name = "Nueva" }),
            (HttpMethod.Put, one, new { name = "Renombrada", version = folder.Version }),
            (HttpMethod.Put, $"{one}/parent", new { parentFolderId = (Guid?)null, version = folder.Version }),
            (HttpMethod.Put, $"{one}/forms", new { version = folder.Version, addFormIds = Array.Empty<Guid>() }),
            (HttpMethod.Delete, $"{one}?version={folder.Version}", null),
        })
        {
            using var response = await SendAsync(client, method, path, body);
            var actual = (response.StatusCode, Code: await CodeAsync(response));
            Assert.True(expected == actual, $"{method} {path}: {actual}, y el resto del módulo {expected}");
        }

        await SaveAsync(tenantId, async (db, ct) =>
            Assert.Equal("Guardada", await db.Set<FormFolder>().AsNoTracking().Select(row => row.Name).SingleAsync(ct)));
    }

    [Fact]
    public async Task The_menu_reads_one_row_per_folder_and_the_panel_cuts_in_sql_with_exact_totals()
    {
        await using var stage = await FormQueryCountStage.OpenAsync(factory, "Topes de carpetas");
        using var loader = await FormsTestData.MemberAsync(factory, stage.Host, stage.TenantId, Permissions.Forms.RecordsCreate);
        var approver = await PersonAsync(stage.Host, stage.TenantId, Permissions.Forms.ApprovalsDecide);
        var (bigId, spreadId) = await SeedVolumeAsync(stage, approver.MemberId);

        // El menú no trae los formularios: con 105 en una carpeta y 2.100 vínculos en otra lee una fila por carpeta.
        (HttpClient Person, string[] Roots)[] menus = [(loader, ["Grande", "Repartida"]), (approver.Client, ["Grande"])];
        foreach (var (person, roots) in menus)
        {
            stage.Recorder.Take();
            Assert.Equal(roots, NamesOf((await ReadAsync(person, $"{Folders}/menu"))!.Value, "folders"));
            var read = Assert.Single(stage.Recorder.Take(), command => ReadsLinks(command));
            Assert.Matches("^\\s*SELECT DISTINCT \\w+\\.\"FolderId\"\\s+FROM", read.Sql);
        }

        // Hasta 100 por carpeta, cortados en la base, con el total de verdad.
        stage.Recorder.Take();
        var big = (await ReadAsync(loader, $"{Folders}/{bigId:D}/panel"))!.Value;
        var bigReads = stage.Recorder.Take();
        AssertCut(big, shown: 100, total: 105);
        Assert.Equal(Enumerable.Range(1, 100).Select(index => $"Formulario {index:D3}"), NamesOf(big, "forms"));
        AssertCut(Assert.Single(big.GetProperty("subfolders").EnumerateArray()), shown: 3, total: 3);
        var forms = Assert.Single(bigReads, command => ReadsLinks(command) && !command.Sql.Contains("GROUP BY", StringComparison.Ordinal));
        Assert.Matches("ROW_NUMBER\\(\\)|LATERAL", forms.Sql);

        // 21 subcarpetas de 100 pasan el tope del panel entero: todas traen lo mismo, ninguna queda vacía y cada una dice que hay más.
        var spread = (await ReadAsync(loader, $"{Folders}/{spreadId:D}/panel"))!.Value;
        Assert.Equal(bigReads.Length, stage.Recorder.Take().Length);
        AssertCut(spread, shown: 0, total: 0);
        var parts = spread.GetProperty("subfolders").EnumerateArray().ToArray();
        Assert.Equal(21, parts.Length);
        Assert.All(parts, part => AssertCut(part, shown: 95, total: 100));
        Assert.InRange(parts.Sum(part => part.GetProperty("forms").GetArrayLength()), 1, FormFolderLimits.MaxPanelForms);

        // El total de quien solo aprueba cuenta lo que puede decidir, no lo que hay en la carpeta.
        var forApprover = (await ReadAsync(approver.Client, $"{Folders}/{bigId:D}/panel"))!.Value;
        AssertCut(forApprover, shown: 1, total: 1);
        Assert.Equal("Approvals", forApprover.GetProperty("forms")[0].GetProperty("openTarget").GetString());

        static bool ReadsLinks(RequestSqlRecorder.Command command) => command.Sql.Contains("\"FormFolderForms\"", StringComparison.Ordinal);

        static void AssertCut(JsonElement folder, int shown, int total) => Assert.Equal((shown, total, total > shown),
            (folder.GetProperty("forms").GetArrayLength(), folder.GetProperty("totalFormCount").GetInt32(),
                folder.GetProperty("hasMoreForms").GetBoolean()));
    }

    /// <summary>Cada ruta que exige un permiso responde 403 a quien tiene cualquiera de los otros, y nunca a quien lo tiene.</summary>
    private static async Task AssertGuardedRoutesAsync(Dictionary<string, Person> people, World world)
    {
        var folder = $"{Folders}/{world.RootId:D}";
        var form = $"{FormsTestData.Forms}/{world.OrderId:D}/folders";
        var catalog = $"{FormsTestData.Catalogs}/{world.CatalogId:D}/folders";
        // Los cuerpos no guardan nada ni para quien puede: sin nombre, con una versión que no es o con otra revisión.
        var none = Array.Empty<Guid>();
        (HttpMethod Method, string Path, object? Body, string Permission)[] guarded =
        [
            (HttpMethod.Get, folder, null, Permissions.Forms.Manage),
            (HttpMethod.Get, $"{folder}/forms", null, Permissions.Forms.Manage),
            (HttpMethod.Post, Folders, new { name = "" }, Permissions.Forms.Manage),
            (HttpMethod.Put, folder, new { name = "Otra", version = 1 }, Permissions.Forms.Manage),
            (HttpMethod.Put, $"{folder}/parent", new { parentFolderId = (Guid?)null, version = 1 }, Permissions.Forms.Manage),
            (HttpMethod.Put, $"{folder}/forms", new { version = 1, addFormIds = none, removeFormIds = none }, Permissions.Forms.Manage),
            (HttpMethod.Delete, $"{folder}?version=1", null, Permissions.Forms.Manage),
            (HttpMethod.Get, form, null, Permissions.Forms.Manage),
            (HttpMethod.Put, form, new { revision = "otra", folderIds = none }, Permissions.Forms.Manage),
            (HttpMethod.Get, catalog, null, Permissions.Forms.CatalogsManage),
            (HttpMethod.Put, catalog, new { revision = "otra", folderIds = none }, Permissions.Forms.CatalogsManage),
        ];
        var failures = new List<string>();
        foreach (var (permission, person) in people)
            foreach (var (method, path, body, required) in guarded)
            {
                using var response = await SendAsync(person.Client, method, path, body);
                var rejected = response.StatusCode == HttpStatusCode.Forbidden;
                if (rejected != (permission != required)) failures.Add($"{method} {path} con {permission}: {(int)response.StatusCode}");
            }
        Assert.True(failures.Count == 0, string.Join('\n', failures));
    }

    /// <summary>
    /// La búsqueda del Asistente y MCP ve lo mismo que el menú: una fila por carpeta, por el nombre publicado y nunca por el del borrador.
    /// </summary>
    private async Task AssertSearchAsync(Guid tenantId, World world, Person approver)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        var reader = scope.ServiceProvider.GetRequiredService<IFormFolderReader>();
        var loads = new FormFolderMenuVisibility(CanManageFolders: false, CanReadForms: false, CanReadRecords: false,
            CanCreateRecords: true, CanDecideApprovals: false, ApprovalViewer: null);

        Assert.Equal(["Comercial", "Comercial / Clientes"], PlacesOf(await SearchAsync("PEDÍDO")));
        var second = await SearchAsync("pedido", page: 2, pageSize: 1);
        Assert.Equal((2, "Comercial / Clientes"), (second.TotalCount, Assert.Single(PlacesOf(second))));
        Assert.Equal(["Comercial", "Comercial / Clientes"], PlacesOf(await SearchAsync("pedido", world.RootId)));
        Assert.Equal(["Comercial / Clientes"], PlacesOf(await SearchAsync("pedido", world.SubId)));
        Assert.Empty(PlacesOf(await SearchAsync("pedido", Guid.NewGuid())));
        foreach (var hidden in new[] { "Encuesta", "2027", "Borrador", "Viejo", "Eliminado", "%" })
            Assert.Empty(PlacesOf(await SearchAsync(hidden)));
        Assert.Equal(["Pedido", "Pedido", "Visita"], (await SearchAsync(null)).Items.Select(row => row.Name));

        var viewer = new FormApprovalViewer(approver.UserId, [world.RoleId], CanReadRecords: false);
        var decides = loads with { CanCreateRecords = false, CanDecideApprovals = true, ApprovalViewer = viewer };
        var pending = Assert.Single((await reader.SearchVisibleMenuFormsAsync(new SearchFormFolderMenuFormsRequest(), decides, Ct)).Items);
        Assert.Equal(("Visita", true), (pending.Name, pending.HasPendingApproval));

        // El nombre por lote es el que ve quien diseña, y de uno que no existe no trae nada.
        var name = Assert.Single(await scope.ServiceProvider.GetRequiredService<IFormReader>()
            .ListNamesAsync([world.OrderId, world.OrderId, Guid.NewGuid()], Ct));
        Assert.Equal((world.OrderId, "Pedido 2027"), (name.Key, name.Value));

        Task<PagedResult<FormFolderPlacedFormRow>> SearchAsync(string? search, Guid? folderId = null, int page = 1, int pageSize = 10) =>
            reader.SearchVisibleMenuFormsAsync(
                new SearchFormFolderMenuFormsRequest { Search = search, FolderId = folderId, Page = page, PageSize = pageSize }, loads, Ct);

        static string[] PlacesOf(PagedResult<FormFolderPlacedFormRow> page) => [.. page.Items.Select(row =>
            row.ParentFolderName is null ? row.FolderName : $"{row.ParentFolderName} / {row.FolderName}")];
    }

    /// <summary>
    /// «Comercial» con dos activos y un borrador, y «Clientes» adentro con otro activo por aprobar y el primero repetido; «Archivo» con uno
    /// dado de baja; «Listas» con solo un catálogo, y «Vacía» con el vínculo de un formulario borrado por la versión anterior.
    /// </summary>
    private async Task<World> SeedAsync(Guid tenantId, Guid ownerId, Guid approverMemberId)
    {
        World world = null!;
        var erasedId = Guid.Empty;
        await SaveAsync(tenantId, async (db, ct) =>
        {
            var root = FormFolder.Create(null, "Comercial").Value;
            var sub = FormFolder.Create(root.Id, "Clientes").Value;
            var archive = FormFolder.Create(null, "Archivo").Value;
            var lists = FormFolder.Create(null, "Listas").Value;
            var empty = FormFolder.Create(null, "Vacía").Value;
            db.AddRange(root, sub, FormFolder.Create(root.Id, "Sin uso").Value, archive, lists, empty);

            var order = AddForm(db, ownerId, "Pedido", "PED", FormAudience.Employees, published: true, root.Id, sub.Id);
            var question = FormDraft.QuestionsFromJson(order.Version!.QuestionsJson)[0];
            Assert.True(order.Definition.SaveDraft("Pedido 2027", "PED", FormAudience.Employees, "Enviar",
                [new(question.FieldId, question.Type, question.Label, null, false, question.MaxLength, null, null, null, null, null, [])],
                [], isPrefixLocked: true, new HashSet<Guid> { question.FieldId }).IsSuccess);
            AddForm(db, ownerId, "Encuesta", "ENC", FormAudience.Customers, published: true, root.Id);
            AddForm(db, ownerId, "Borrador", "BOR", FormAudience.Employees, published: false, root.Id);
            var visit = AddForm(db, ownerId, "Visita", "VIS", FormAudience.Both, published: true, sub.Id);
            Assert.True(AddForm(db, ownerId, "Viejo", "VIE", FormAudience.Employees, published: true, archive.Id)
                .State.Deactivate(ownerId, StartUtc).IsSuccess);
            erasedId = AddForm(db, ownerId, "Eliminado", "ELI", FormAudience.Both, published: true, empty.Id).Definition.Id;

            var roleId = await RoleOfAsync(db, approverMemberId, ct);
            var record = FormRecord.CreateMember(visit.Definition.Id, visit.Version!.Id, visit.State.IssueNextNumber(),
                $"whatsapp:{Guid.CreateVersion7():D}", "whatsapp", ownerId, [], StartUtc, StartUtc);
            record.RequestApproval();
            db.AddRange(record, FormApprovalTask.Create(visit.Definition.Id, record.Id, roleId, StartUtc, submitterMayDecide: true,
                rejectReasonRequired: false));
            var catalog = FormCatalog.CreateManual("Zonas", null, FormCatalogValueType.Text);
            db.AddRange(catalog, FormFolderCatalog.Create(lists.Id, catalog.Id, StartUtc, ownerId));
            world = new World(root.Id, sub.Id, archive.Id, lists.Id, empty.Id, order.Definition.Id, catalog.Id, roleId);
        });
        await SaveAsync(tenantId, async (db, ct) => Assert.Equal(1, await db.Database.ExecuteSqlAsync(
            $"""UPDATE tenant."FormDefinitions" SET "IsDeleted" = true WHERE "TenantId" = {tenantId} AND "Id" = {erasedId}""", ct)));
        return world;
    }

    private static (FormDefinition Definition, FormDefinitionState State, FormVersion? Version) AddForm(ApplicationDbContext db, Guid ownerId,
        string name, string prefix, FormAudience audience, bool published, params Guid[] folderIds)
    {
        var definition = FormDefinition.Create(name, prefix, audience, "Enviar", [FormQueryCountStage.TextQuestion()], []).Value;
        var state = FormDefinitionState.Create(definition.Id);
        db.AddRange(definition, state);
        db.AddRange(folderIds.Select(folderId => FormFolderForm.Create(folderId, definition.Id, StartUtc, ownerId)));
        if (!published) return (definition, state, null);

        state.LockPrefix(StartUtc);
        var version = FormVersion.Seal(definition, 1, ownerId, StartUtc).Value;
        var publication = FormPublication.Create(definition.Id, version.Id, ownerId, StartUtc);
        Assert.True(publication.BeginPreparing().IsSuccess);
        Assert.True(publication.PublishAndActivate(state, StartUtc).IsSuccess);
        db.AddRange(version, publication);
        return (definition, state, version);
    }

    /// <summary>
    /// «Grande» con 105 formularios y tres de ellos también en «Pocos»; «Repartida» con 21 subcarpetas de los mismos 100, y «Vacía». Quien
    /// aprueba tiene una sola respuesta para decidir, del 104.
    /// </summary>
    private static async Task<(Guid BigId, Guid SpreadId)> SeedVolumeAsync(FormQueryCountStage stage, Guid approverMemberId)
    {
        var big = FormFolder.Create(null, "Grande").Value;
        var few = FormFolder.Create(big.Id, "Pocos").Value;
        var spread = FormFolder.Create(null, "Repartida").Value;
        await stage.SaveAsync(async (db, _, ct) =>
        {
            FormQueryForm[] forms = [.. Enumerable.Range(1, 105).Select(index => FormQueryCountStage.Publish(db, $"Formulario {index:D3}",
                $"F{index:D3}", stage.OwnerId, FormQueryCountStage.TextQuestion()))];
            FormFolder[] parts = [.. Enumerable.Range(1, 21).Select(index => FormFolder.Create(spread.Id, $"Parte {index:D2}").Value)];
            db.AddRange(big, few, spread, FormFolder.Create(null, "Vacía").Value);
            db.AddRange(parts);
            Link(big, forms);
            Link(few, [forms[100], forms[101], forms[103]]);
            foreach (var part in parts) Link(part, forms[..100]);

            var record = FormQueryCountStage.AddRecord(db, forms[103], stage.OwnerId, minute: 0);
            record.RequestApproval();
            db.Add(FormApprovalTask.Create(forms[103].Id, record.Id, await RoleOfAsync(db, approverMemberId, ct), record.SubmittedAtUtc,
                submitterMayDecide: true, rejectReasonRequired: false));

            void Link(FormFolder folder, FormQueryForm[] placed) =>
                db.AddRange(placed.Select(form => FormFolderForm.Create(folder.Id, form.Id, StartUtc, stage.OwnerId)));
        }, Ct);
        return (big.Id, spread.Id);
    }

    private static Task<Guid> RoleOfAsync(ApplicationDbContext db, Guid memberId, CancellationToken ct) =>
        db.Set<RoleAssignment>().Where(row => row.MemberId == memberId).Select(row => row.RoleId).SingleAsync(ct);

    /// <summary>Una persona que entra como empresa con un rol que da exactamente esos permisos.</summary>
    private async Task<Person> PersonAsync(WebApplicationFactory<Program> host, Guid tenantId, params string[] permissions)
    {
        var client = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var account = await AccountJourney.RegisterAsync(host, client, Ct);
        var memberId = await OrganizationJourney.AddActiveMemberAsync(factory, tenantId, account.UserId, Ct);
        await FormsTestData.GrantAsync(factory, tenantId, memberId, permissions);
        await AccountJourney.AuthorizeAsync(client, "business", Ct, tenantId);
        return new Person(client, account.UserId, memberId);
    }

    private async Task SaveAsync(Guid tenantId, Func<ApplicationDbContext, CancellationToken, Task> work)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var db = services.GetRequiredService<ApplicationDbContext>();
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            await work(db, ct);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess, saved.IsFailure ? saved.Error.Code : null);
    }

    /// <summary>Una lectura del catálogo del Asistente en nombre de esa persona, como la ejecuta un turno.</summary>
    private async Task<Result<CapabilityData>> AssistantReadAsync(Guid tenantId, Guid userId, string key, object arguments)
    {
        await using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.Replace(ServiceDescriptor.Singleton<ICurrentUser>(new Actor(userId)))));
        await using var scope = host.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenantId, TenantKind.Business);
        var source = scope.ServiceProvider.GetServices<IReadCapabilitySource>()
            .Single(row => row.Capabilities.Any(capability => capability.Key == key));
        return await source.ExecuteAsync(source.Capabilities.Single(capability => capability.Key == key),
            new CapabilityArguments(JsonSerializer.SerializeToElement(arguments)), Ct);
    }

    private static JsonElement Projection(CapabilityData data) =>
        JsonSerializer.SerializeToElement(data.AssistantProjection!.Data, JsonSerializerOptions.Web);

    private sealed class Actor(Guid id) : ICurrentUser
    {
        public Guid? UserId => id;
        public Access? Access => Domain.Users.Access.Business;
    }

    /// <summary>El cuerpo de una lectura, o null si responde 403. Cualquier otro estado rompe con lo que dijo la Api.</summary>
    private static async Task<JsonElement?> ReadAsync(HttpClient client, string path)
    {
        using var response = await client.GetAsync(path, Ct);
        if (response.StatusCode == HttpStatusCode.Forbidden) return null;
        var body = await response.Content.ReadAsStringAsync(Ct);
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"{path}: {(int)response.StatusCode} {body}");
        using var json = JsonDocument.Parse(body);
        return json.RootElement.Clone();
    }

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, HttpMethod method, string path, object? body)
    {
        using var request = new HttpRequestMessage(method, path);
        if (body is not null) request.Content = JsonContent.Create(body);
        if (method == HttpMethod.Post) request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
        return await client.SendAsync(request, Ct);
    }

    private static async Task<string?> CodeAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString();

    private static void AssertLines(string who, string[]? expected, string[]? actual)
    {
        string[] wanted = expected ?? ["403"], got = actual ?? ["403"];
        Assert.True(wanted.SequenceEqual(got), $"{who}: se esperaba [{string.Join(" | ", wanted)}] y llegó [{string.Join(" | ", got)}]");
    }

    private static string[] AllOpenIn(string target) =>
        [$"Comercial: Encuesta en {target}", $"Comercial: Pedido en {target}", $"Clientes: Pedido en {target}", $"Clientes: Visita en {target}"];

    // «Carpeta: formulario en destino», con «y carga» si ofrece agregar una respuesta. Acá todos los totales son los que se ven.
    private static string[] LinesOf(JsonElement panel)
    {
        return [.. Lines(panel), .. panel.GetProperty("subfolders").EnumerateArray().SelectMany(Lines)];

        static string[] Lines(JsonElement folder)
        {
            var name = folder.GetProperty("name").GetString();
            var forms = folder.GetProperty("forms").EnumerateArray().ToArray();
            Assert.Equal(forms.Length, folder.GetProperty("totalFormCount").GetInt32());
            return forms.Length == 0
                ? [$"{name}: nada"]
                : [.. forms.Select(form => $"{name}: {form.GetProperty("name").GetString()} en {form.GetProperty("openTarget").GetString()}"
                    + (form.GetProperty("canAddRecord").GetBoolean() ? " y carga" : ""))];
        }
    }

    private static string[] NamesOf(JsonElement body, string property) =>
        [.. body.GetProperty(property).EnumerateArray().Select(item => item.GetProperty("name").GetString()!)];

    private static string[] LabelsOf(JsonElement page) =>
        [.. page.GetProperty("items").EnumerateArray().Select(folder => IsNull(folder, "parentName")
            ? folder.GetProperty("name").GetString()!
            : $"{folder.GetProperty("parentName").GetString()} / {folder.GetProperty("name").GetString()}")];

    private static bool IsNull(JsonElement item, string property) =>
        !item.TryGetProperty(property, out var value) || value.ValueKind == JsonValueKind.Null;

    private sealed record Person(HttpClient Client, Guid UserId, Guid MemberId);

    private sealed record World(Guid RootId, Guid SubId, Guid ArchiveId, Guid ListsId, Guid EmptyId, Guid OrderId, Guid CatalogId, Guid RoleId);
}

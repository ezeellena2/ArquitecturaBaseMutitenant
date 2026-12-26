using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

/// <summary>
/// El filtro «Carpeta» (E26, B5): en los cinco listados, con más de una página, la raíz con sus subcarpetas sin repetir filas, lo que no
/// tiene carpeta, una carpeta ajena y los chips de cada fila; sus opciones, que nombran toda carpeta de una fila y nada que la persona no vea,
/// y la revisión con la que se eligen las carpetas de una fila.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class FormFolderListFilterTests(ApiFactory factory)
{
    private const string Folders = FormFolderTestData.Folders;
    private const string Forms = FormsTestData.Forms;
    private static readonly DateTime StartUtc = new(2026, 12, 21, 12, 0, 0, DateTimeKind.Utc);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Every_list_filters_by_folder_page_by_page_without_repeating_losing_or_leaking_rows()
    {
        await using var stage = await FormQueryCountStage.OpenAsync(factory, "Filtro por carpeta");
        var world = await SeedListsAsync(stage);
        var foreignFolder = await ForeignFolderAsync("Filtro ajeno");
        var offered = (await WalkAsync(stage.Client, $"{Folders}/options?scope=forms", pageSize: 100)).Select(IdOf).ToList();

        (string List, Guid[] Ids)[] lists =
        [
            (Forms, world.FormIds), ($"{Forms}/overview", world.FormIds), ($"{Forms}/entry", world.FormIds),
            ($"{Forms}/pending", world.FormIds), (FormsTestData.Catalogs, world.CatalogIds),
        ];
        foreach (var (list, ids) in lists)
        {
            // Los 23 del árbol, tres de ellos en la raíz y también en la subcarpeta, en tres páginas y una más vacía.
            Assert.Equal(ids[..23].Order(), await IdsAsync($"{list}?folderId={world.RootId:D}"));
            Assert.Equal(ids[9..23].Order(), await IdsAsync($"{list}?folderId={world.SubId:D}"));
            Assert.Equal(ids[19..23].Order(), await IdsAsync($"{list}?folderId={world.RootId:D}&search=ELEMENTO%202"));
            Assert.Equal([ids[23]], await IdsAsync($"{list}?withoutFolder=true"));

            // Una carpeta de otra organización contesta igual que una inventada: no trae nada ni dice por qué.
            var invented = await ReadAsync(stage.Client, $"{list}?folderId={Guid.NewGuid():D}");
            Assert.Equal(0, invented.GetProperty("totalCount").GetInt32());
            Assert.Equal(invented.GetRawText(), (await ReadAsync(stage.Client, $"{list}?folderId={foreignFolder:D}")).GetRawText());
            using var both = await stage.Client.GetAsync($"{list}?folderId={world.RootId:D}&withoutFolder=true", Ct);
            Assert.Equal(HttpStatusCode.BadRequest, both.StatusCode);
            Assert.Equal(FormFolderErrors.InvalidFilterCode, await CodeAsync(both));

            // Tres chips cortados en la base, con el total de las seis y en el orden de las opciones: el de la base, no el de los bytes.
            stage.Recorder.Take();
            var row = Assert.Single((await ReadAsync(stage.Client, $"{list}?search=seis")).GetProperty("items").EnumerateArray());
            Assert.Equal(6, row.GetProperty("folderCount").GetInt32());
            var chips = row.GetProperty("folders").EnumerateArray().ToArray();
            Assert.Equal(["Álamo", "Álamo / Riego", "bodega"], chips.Select(LabelOf));
            Assert.Equal(offered.Where(id => world.SixFolderIds.Contains(id)).Take(3), chips.Select(IdOf));
            var badges = Assert.Single(stage.Recorder.Take(), command => command.Sql.Contains("\"Icon\"", StringComparison.Ordinal));
            Assert.Matches("ROW_NUMBER\\(\\)|LATERAL", badges.Sql);
        }

        await AssertVersionsAsync(stage, world);

        async Task<IEnumerable<Guid>> IdsAsync(string list) => (await WalkAsync(stage.Client, list)).Select(IdOf).Order();
    }

    /// <summary>
    /// Quien solo carga ve también los de otra audiencia y los dados de baja que cargó, y quien solo aprueba, los que tienen algo por decidir
    /// aunque estén dados de baja. Ninguno está en el menú, y todas sus carpetas tienen que estar en el filtro; ninguna opción da vacío.
    /// </summary>
    [Fact]
    public async Task Folder_options_cover_every_folder_shown_in_entry_and_pending_lists()
    {
        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Carpetas de los listados");
        using var owner = client;
        var loader = await PersonAsync(tenantId, Permissions.Forms.RecordsCreate);
        var newcomer = await PersonAsync(tenantId, Permissions.Forms.RecordsCreate);
        var approver = await PersonAsync(tenantId, Permissions.Forms.ApprovalsDecide);
        await SeedHiddenFromMenuAsync(tenantId, ownerId, loader.UserId, approver.MemberId);

        string[] entry = [$"{Forms}/entry?pageSize=50", $"{Forms}/entry?status=deactivated&pageSize=50"];
        await AssertCoveredAsync(loader, ["Clientes", "Obras", "Obras / Terminadas"], entry);
        await AssertCoveredAsync(newcomer, ["Clientes"], entry);
        await AssertCoveredAsync(approver, ["Reclamos"], [$"{Forms}/pending?pageSize=50"]);

        static async Task AssertCoveredAsync(Person person, string[] expected, string[] lists)
        {
            var options = (await ReadAsync(person.Client, $"{Folders}/options?scope=forms&pageSize=50"))
                .GetProperty("items").EnumerateArray().ToArray();
            Assert.Equal(expected, options.Select(LabelOf));
            Assert.Empty((await ReadAsync(person.Client, $"{Folders}/menu")).GetProperty("folders").EnumerateArray());

            var shown = new HashSet<Guid>();
            foreach (var list in lists)
                foreach (var row in (await ReadAsync(person.Client, list)).GetProperty("items").EnumerateArray())
                    shown.UnionWith(row.GetProperty("folders").EnumerateArray().Select(IdOf));
            Assert.NotEmpty(shown);
            Assert.Empty(shown.Except(options.Select(IdOf)));

            foreach (var option in options)
            {
                var rows = 0;
                foreach (var list in lists)
                    rows += (await ReadAsync(person.Client, $"{list}&folderId={IdOf(option):D}")).GetProperty("totalCount").GetInt32();
                Assert.True(rows > 0, $"Filtrar por «{LabelOf(option)}» da vacío.");
            }
        }
    }

    [Fact]
    public async Task Options_search_and_page_500_folders_and_ids_only_name_what_the_person_sees()
    {
        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Quinientas carpetas");
        using var owner = client;
        using var catalogReader = await FormsTestData.MemberAsync(factory, tenantId, Permissions.Forms.CatalogsRead);
        using var reader = await FormsTestData.MemberAsync(factory, tenantId, Permissions.Forms.Read, Permissions.Forms.CatalogsRead);
        var (depot, shelves, plain, percent) = await SeedFiveHundredAsync(tenantId, ownerId);

        // Al tope, de a 100: están todas y cada subcarpeta va después de su raíz.
        var all = (await WalkAsync(owner, $"{Folders}/options?rootsOnly=false", pageSize: 100)).Select(IdOf).ToList();
        Assert.Equal(FormFolder.MaxPerOrganization, all.Count);
        Assert.Equal([depot.Id, .. shelves.Select(shelf => shelf.Id)], all.GetRange(all.IndexOf(depot.Id), shelves.Length + 1));

        // Sin tildes ni mayúsculas, y por el nombre de la raíz también trae lo de adentro. Los comodines son letras.
        Assert.Equal([depot.Id, .. shelves.Select(shelf => shelf.Id)],
            (await WalkAsync(owner, $"{Folders}/options?search=deposito%20NANDU", pageSize: 20)).Select(IdOf));
        Assert.Equal([shelves[19].Id], (await WalkAsync(owner, $"{Folders}/options?search=ESTANTE%202")).Select(IdOf));
        foreach (var wildcard in new[] { "%25", "_" })
            Assert.Equal([percent.Id], (await WalkAsync(owner, $"{Folders}/options?search={wildcard}")).Select(IdOf));
        Assert.Equal(480, await CountAsync(owner, "rootsOnly=true"));
        Assert.Equal(479, await CountAsync(owner, $"rootsOnly=true&excludeFolderId={depot.Id:D}"));

        // Por identificador: ni la borrada, ni la ajena, ni una inventada, ni dos veces la misma.
        using (var deleted = await owner.DeleteAsync($"{Folders}/{plain[0].Id:D}?version={plain[0].Version}", Ct))
            Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        var foreign = await ForeignFolderAsync("Opciones ajenas");
        var named = await ReadAsync(owner, ByIds(shelves[6].Id, plain[0].Id, foreign, Guid.NewGuid(), depot.Id, depot.Id));
        Assert.Equal(["Depósito Ñandú", "Depósito Ñandú / Estante 07"], named.GetProperty("items").EnumerateArray().Select(LabelOf));
        Assert.Equal(2, named.GetProperty("totalCount").GetInt32());

        // Cien entran y ciento una no; un identificador vacío o mal escrito tampoco.
        Assert.Equal(100, (await ReadAsync(owner, ByIds([.. plain[1..101].Select(folder => folder.Id)]))).GetProperty("totalCount").GetInt32());
        foreach (var path in new[]
        {
            ByIds([.. plain[1..102].Select(folder => folder.Id)]), ByIds(depot.Id, Guid.Empty), $"{Folders}/options?ids=no-es-un-id",
        })
        {
            using var rejected = await owner.GetAsync(path, Ct);
            Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
        }

        // La 2 tiene solo un catálogo y la 3 solo un borrador: ids y scope no muestran la que ese permiso no ve.
        var pair = ByIds(plain[1].Id, plain[2].Id, plain[3].Id);
        Assert.Equal([plain[1].Id], await IdsAsync(catalogReader, pair));
        Assert.Equal([plain[1].Id, plain[2].Id], await IdsAsync(reader, pair));
        Assert.Equal([plain[2].Id], await IdsAsync(reader, pair + "&scope=forms"));
        Assert.Equal([plain[1].Id], await IdsAsync(reader, pair + "&scope=catalogs"));
        foreach (var (person, query) in new[] { (catalogReader, "scope=forms"), (catalogReader, "rootsOnly=true"), (reader, "rootsOnly=true") })
        {
            using var forbidden = await person.GetAsync($"{Folders}/options?{query}", Ct);
            Assert.True(forbidden.StatusCode == HttpStatusCode.Forbidden, $"{query}: {(int)forbidden.StatusCode}");
        }

        static string ByIds(params Guid[] ids) => $"{Folders}/options?pageSize=100&" + string.Join('&', ids.Select(id => $"ids={id:D}"));

        static async Task<int> CountAsync(HttpClient person, string query) =>
            (await ReadAsync(person, $"{Folders}/options?{query}")).GetProperty("totalCount").GetInt32();

        static async Task<Guid[]> IdsAsync(HttpClient person, string path) =>
            [.. (await ReadAsync(person, path)).GetProperty("items").EnumerateArray().Select(IdOf)];
    }

    /// <summary>
    /// La revisión para asignar sale de las carpetas y no del diseño: guardar el borrador no frena a quien estaba eligiendo carpetas. Elegir
    /// sí deja vieja la carpeta que otra persona tiene abierta.
    /// </summary>
    [Fact]
    public async Task Saving_the_draft_never_makes_a_folder_choice_stale_and_choosing_makes_an_open_folder_stale()
    {
        var (client, _, _) = await FormsTestData.BusinessAsync(factory, "Diseño y carpetas a la vez");
        using var owner = client;
        var folder = await FormFolderTestData.CreateFolderAsync(owner, "Finanzas");
        var form = await FormFolderTestData.CreateDraftFormAsync(owner, "Rendición");
        var path = $"{Forms}/{IdOf(form):D}";
        var seen = await ReadAsync(owner, $"{path}/folders");

        using (var saved = await owner.PutAsJsonAsync($"{path}/draft", new
        {
            name = "Rendición de gastos",
            prefix = form.GetProperty("prefix").GetString(),
            audience = "Employees",
            submitLabel = "Enviar",
            questions = new[] { new { type = "ShortText", label = "Motivo", required = false } },
            titles = Array.Empty<object>(),
            version = form.GetProperty("version").GetUInt32(),
        }, Ct))
            Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        Assert.Equal(seen.GetRawText(), (await ReadAsync(owner, $"{path}/folders")).GetRawText());

        using (var chosen = await owner.PutAsJsonAsync($"{path}/folders",
            new { revision = seen.GetProperty("revision").GetString(), folderIds = new[] { IdOf(folder) } }, Ct))
            Assert.Equal(HttpStatusCode.OK, chosen.StatusCode);
        using var stale = await owner.PutAsJsonAsync($"{Folders}/{IdOf(folder):D}/forms",
            new { version = folder.GetProperty("version").GetUInt32(), removeFormIds = new[] { IdOf(form) } }, Ct);
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
    }

    /// <summary>
    /// El número que piden las acciones del Asistente y MCP para asignar: sale de las seis carpetas y no de los tres chips, uno sin carpetas
    /// también lo tiene, y es el mismo que devuelve la ruta.
    /// </summary>
    private static async Task AssertVersionsAsync(FormQueryCountStage stage, ListWorld world)
    {
        var (six, none) = (FormFolderMembershipRevision.ToVersion(world.SixFolderIds), FormFolderMembershipRevision.ToVersion([]));
        await stage.SaveAsync(async (_, services, ct) =>
        {
            var reader = services.GetRequiredService<IFormFolderReader>();
            var forms = await reader.ListFormFolderVersionsAsync([world.FormIds[24], world.FormIds[23]], ct);
            Assert.Equal((six, none), (forms[world.FormIds[24]], forms[world.FormIds[23]]));
            var catalogs = await reader.ListCatalogFolderVersionsAsync([world.CatalogIds[24], world.CatalogIds[23]], ct);
            Assert.Equal((six, none), (catalogs[world.CatalogIds[24]], catalogs[world.CatalogIds[23]]));

            // La pantalla muestra tres; el Asistente y MCP reciben las seis.
            Assert.Equal(6, Assert.Single(await reader.ListFormBadgesAsync([world.FormIds[24]], FormFolderLimits.MaxReadFolders, ct)).Value.Badges.Count);
            Assert.Equal(6, Assert.Single(await reader.ListCatalogBadgesAsync([world.CatalogIds[24]], FormFolderLimits.MaxReadFolders, ct)).Value.Badges.Count);
        }, Ct);
        foreach (var path in new[] { $"{Forms}/{world.FormIds[24]:D}/folders", $"{FormsTestData.Catalogs}/{world.CatalogIds[24]:D}/folders" })
            Assert.Equal(six, (await ReadAsync(stage.Client, path)).GetProperty("version").GetUInt32());
    }

    /// <summary>
    /// 25 formularios publicados, cada uno con una respuesta que el dueño puede decidir, y 25 catálogos en los mismos lugares: del 1 al 12 en
    /// «Operaciones», del 10 al 23 en «Obras», adentro; el 24 sin carpeta y el 25 en otras seis.
    /// </summary>
    private static async Task<ListWorld> SeedListsAsync(FormQueryCountStage stage)
    {
        var ownerMemberId = await stage.OwnerMemberIdAsync(Ct);
        var root = FormFolder.Create(null, "Operaciones").Value;
        var sub = FormFolder.Create(root.Id, "Obras").Value;
        var zone = FormFolder.Create(null, "Zona").Value;
        var shed = FormFolder.Create(null, "bodega").Value;
        var grove = FormFolder.Create(null, "Álamo").Value;
        FormFolder[] six = [zone, FormFolder.Create(zone.Id, "Sur").Value, shed, FormFolder.Create(shed.Id, "Estantes").Value,
            grove, FormFolder.Create(grove.Id, "Riego").Value];
        Guid[] formIds = new Guid[25], catalogIds = new Guid[25];
        await stage.SaveAsync((db, _, _) =>
        {
            var role = Role.Create("Aprobadores", null, RoleScope.Organization, null, [Permissions.Forms.ApprovalsDecide]).Value;
            db.AddRange(role, RoleAssignment.Assign(ownerMemberId, role.Id, role.Scope, null, null).Value, root, sub);
            db.AddRange(six);
            for (var index = 1; index <= 25; index++)
            {
                FormFolder[] places = index switch
                {
                    <= 9 => [root],
                    <= 12 => [root, sub],
                    <= 23 => [sub],
                    24 => [],
                    _ => six,
                };
                var name = index == 25 ? "Seis carpetas" : $"Elemento {index:D2}";
                var form = FormQueryCountStage.Publish(db, name, $"E{index:D2}", stage.OwnerId, FormQueryCountStage.TextQuestion());
                var record = FormQueryCountStage.AddRecord(db, form, stage.OwnerId, index);
                record.RequestApproval();
                var catalog = FormCatalog.CreateManual(name, null, FormCatalogValueType.Text);
                db.AddRange(catalog, FormApprovalTask.Create(form.Id, record.Id, role.Id, record.SubmittedAtUtc, submitterMayDecide: true,
                    rejectReasonRequired: false));
                db.AddRange(places.Select(folder => FormFolderForm.Create(folder.Id, form.Id, StartUtc, stage.OwnerId)));
                db.AddRange(places.Select(folder => FormFolderCatalog.Create(folder.Id, catalog.Id, StartUtc, stage.OwnerId)));
                (formIds[index - 1], catalogIds[index - 1]) = (form.Id, catalog.Id);
            }

            return Task.CompletedTask;
        }, Ct);
        return new ListWorld(root.Id, sub.Id, [.. six.Select(folder => folder.Id)], formIds, catalogIds);
    }

    /// <summary>
    /// «Clientes» con uno activo para clientes; «Obras / Terminadas» con uno dado de baja donde esa persona cargó una respuesta, ya anulada;
    /// «Reclamos» con otro dado de baja y una respuesta por decidir, y «Nadie» con uno dado de baja sin respuestas.
    /// </summary>
    private Task SeedHiddenFromMenuAsync(Guid tenantId, Guid ownerId, Guid loaderId, Guid approverMemberId) =>
        SaveAsync(tenantId, async (db, ct) =>
        {
            var works = FormFolder.Create(null, "Obras").Value;
            var done = FormFolder.Create(works.Id, "Terminadas").Value;
            var customers = FormFolder.Create(null, "Clientes").Value;
            var claims = FormFolder.Create(null, "Reclamos").Value;
            var nobody = FormFolder.Create(null, "Nadie").Value;
            db.AddRange(works, done, customers, claims, nobody);

            AddForm(db, ownerId, "Encuesta", "ENC", FormAudience.Customers, customers.Id);
            var work = AddForm(db, ownerId, "Parte de obra", "OBR", FormAudience.Employees, done.Id);
            var own = AddRecord(db, work, loaderId);
            own.Void(ownerId, "Repetida", StartUtc);
            var claim = AddForm(db, ownerId, "Reclamo", "REC", FormAudience.Employees, claims.Id);
            var pending = AddRecord(db, claim, ownerId);
            pending.RequestApproval();
            var roleId = await db.Set<RoleAssignment>().Where(row => row.MemberId == approverMemberId).Select(row => row.RoleId).SingleAsync(ct);
            db.Add(FormApprovalTask.Create(claim.Id, pending.Id, roleId, StartUtc, submitterMayDecide: false, rejectReasonRequired: false));
            var unused = AddForm(db, ownerId, "Interno", "INT", FormAudience.Employees, nobody.Id);
            foreach (var form in new[] { work, claim, unused }) Assert.True(form.State.Deactivate(ownerId, StartUtc).IsSuccess);
        });

    private static FormQueryForm AddForm(ApplicationDbContext db, Guid ownerId, string name, string prefix, FormAudience audience, Guid folderId)
    {
        var definition = FormDefinition.Create(name, prefix, audience, "Enviar", [FormQueryCountStage.TextQuestion()], []).Value;
        var state = FormDefinitionState.Create(definition.Id);
        state.LockPrefix(StartUtc);
        var version = FormVersion.Seal(definition, 1, ownerId, StartUtc).Value;
        var publication = FormPublication.Create(definition.Id, version.Id, ownerId, StartUtc);
        Assert.True(publication.BeginPreparing().IsSuccess);
        Assert.True(publication.PublishAndActivate(state, StartUtc).IsSuccess);
        db.AddRange(definition, state, version, publication, FormFolderForm.Create(folderId, definition.Id, StartUtc, ownerId));
        return new FormQueryForm(definition, state, version);
    }

    private static FormRecord AddRecord(ApplicationDbContext db, FormQueryForm form, Guid userId)
    {
        var record = FormRecord.CreateMember(form.Id, form.Version.Id, form.State.IssueNextNumber(), $"web:{Guid.CreateVersion7():D}",
            FormRecord.WebChannel, userId, [], StartUtc, StartUtc);
        db.Add(record);
        return record;
    }

    /// <summary>El tope de la organización: 478 sueltas, una con 20 adentro y una con los comodines de la búsqueda en el nombre.</summary>
    private async Task<(FormFolder Depot, FormFolder[] Shelves, FormFolder[] Plain, FormFolder Percent)> SeedFiveHundredAsync(
        Guid tenantId, Guid ownerId)
    {
        var depot = FormFolder.Create(null, "Depósito Ñandú").Value;
        FormFolder[] shelves = [.. Enumerable.Range(1, 20).Select(index => FormFolder.Create(depot.Id, $"Estante {index:D2}").Value)];
        FormFolder[] plain = [.. Enumerable.Range(1, 478).Select(index => FormFolder.Create(null, $"Carpeta {index:D3}").Value)];
        var percent = FormFolder.Create(null, "100%_hecho").Value;
        await SaveAsync(tenantId, (db, _) =>
        {
            db.AddRange(depot, percent);
            db.AddRange(shelves);
            db.AddRange(plain);
            var catalog = FormCatalog.CreateManual("Zonas", null, FormCatalogValueType.Text);
            var draft = FormDefinition.Create("Borrador", "BOR", FormAudience.Employees, "Enviar", [FormQueryCountStage.TextQuestion()], []).Value;
            db.AddRange(catalog, draft, FormDefinitionState.Create(draft.Id), FormFolderCatalog.Create(plain[1].Id, catalog.Id, StartUtc, ownerId),
                FormFolderForm.Create(plain[2].Id, draft.Id, StartUtc, ownerId));
            return Task.CompletedTask;
        });
        return (depot, shelves, plain, percent);
    }

    private async Task<Guid> ForeignFolderAsync(string organization)
    {
        var (client, _, _) = await FormsTestData.BusinessAsync(factory, organization);
        using var foreign = client;
        var form = (await FormFolderTestData.CreateDraftFormAsync(foreign, "Ajeno")).GetProperty("id").GetGuid();
        return (await FormFolderTestData.CreateFolderAsync(foreign, "Ajena", null, null, form)).GetProperty("id").GetGuid();
    }

    /// <summary>Una persona que entra como empresa con un rol que da exactamente ese permiso.</summary>
    private async Task<Person> PersonAsync(Guid tenantId, string permission)
    {
        var client = FormsTestData.Client(factory);
        var account = await AccountJourney.RegisterAsync(factory, client, Ct);
        var memberId = await OrganizationJourney.AddActiveMemberAsync(factory, tenantId, account.UserId, Ct);
        await FormsTestData.GrantAsync(factory, tenantId, memberId, permission);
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

    /// <summary>Todas las filas, de a una página hasta la primera vacía: ninguna se repite y el total es el de verdad en todas.</summary>
    private static async Task<List<JsonElement>> WalkAsync(HttpClient client, string list, int pageSize = 10)
    {
        var rows = new List<JsonElement>();
        var totals = new HashSet<int>();
        for (var page = 1; ; page++)
        {
            var body = await ReadAsync(client, $"{list}&page={page}&pageSize={pageSize}");
            totals.Add(body.GetProperty("totalCount").GetInt32());
            if (body.GetProperty("items").GetArrayLength() == 0) break;
            rows.AddRange(body.GetProperty("items").EnumerateArray());
        }

        Assert.Equal(rows.Count, Assert.Single(totals));
        Assert.Equal(rows.Count, rows.Select(IdOf).Distinct().Count());
        return rows;
    }

    private static async Task<JsonElement> ReadAsync(HttpClient client, string path)
    {
        using var response = await client.GetAsync(path, Ct);
        var body = await response.Content.ReadAsStringAsync(Ct);
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"{path}: {(int)response.StatusCode} {body}");
        using var json = JsonDocument.Parse(body);
        return json.RootElement.Clone();
    }

    private static async Task<string?> CodeAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString();

    private static Guid IdOf(JsonElement item) => item.GetProperty("id").GetGuid();

    // «Raíz» o «Raíz / Subcarpeta», igual para una opción y para un chip.
    private static string LabelOf(JsonElement folder)
    {
        var name = folder.GetProperty("name").GetString()!;
        return folder.TryGetProperty("parentName", out var parent) && parent.GetString() is { } root ? $"{root} / {name}" : name;
    }

    private sealed record Person(HttpClient Client, Guid UserId, Guid MemberId);

    private sealed record ListWorld(Guid RootId, Guid SubId, Guid[] SixFolderIds, Guid[] FormIds, Guid[] CatalogIds);
}

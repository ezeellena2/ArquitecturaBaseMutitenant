using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Integrations;

/// <summary>
/// Las carpetas por MCP (E26) como las usa una IA conectada, solo con lo que devuelve cada herramienta: el recorrido entero, qué queda
/// sin cada permiso, los textos raros, los pedidos que se contradicen y la ayuda que le llega a cada credencial.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class McpFormFolderTests(ApiFactory factory)
{
    private static readonly DateTime StartUtc = new(2026, 12, 20, 12, 0, 0, DateTimeKind.Utc);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_client_organizes_forms_and_catalogs_using_only_what_each_tool_returns()
    {
        var (owner, organization, ownerId) = await BusinessAsync("Carpetas por MCP");
        using var client = owner;
        await FormsTestData.SeedPublishedFormAsync(factory, organization, ownerId, "Remito", "REM", 0, StartUtc);
        await FormsTestData.CreateManualAsync(factory, organization, "Rubros", ("A", "Servicios"));
        var token = await McpTestData.IssueAsync(owner, Permissions.Forms.Manage, Permissions.Forms.CatalogsManage);
        using var mcp = McpTestData.Client(factory);

        var form = Assert.Single(await RowsAsync("org_forms_v1", new { page = 1, pageSize = 10, withoutFolder = true }));
        var catalog = Assert.Single(await RowsAsync("org_form_catalogs_v1", new { page = 1, pageSize = 10, withoutFolder = true }));

        // Repetir el alta con la misma clave no crea otra carpeta.
        var create = new { name = "Operaciones", icon = "🚚", idempotencyKey = Guid.NewGuid() };
        var root = Id(await CallAsync("formfolders_create_v1", create));
        Assert.Equal(root, Id(await CallAsync("formfolders_create_v1", create)));
        var dispatch = await CreateAsync("Despacho", root);
        await CreateAsync("Rutas", root);
        var sales = await CreateAsync("Ventas");
        var archive = await CreateAsync("Archivo");

        // Se asigna con la versión del listado y se sigue con la que devolvió la anterior; una vieja ya no sirve.
        var first = await CallAsync("forms_folders_assign_v1", new { target = Id(form), version = FoldersVersion(form), folders = new[] { dispatch } });
        var second = await CallAsync("forms_folders_assign_v1", new { target = Id(form), version = Version(first), folders = new[] { root, sales, archive } });
        Assert.Equal(4, second.GetProperty("folderIds").GetArrayLength());
        await McpTestData.RejectedAsync(mcp, token, "forms_folders_assign_v1",
            new { target = Id(form), version = Version(first), folders = new[] { new { op = "remove", value = sales } } }, RequestErrors.ConcurrencyConflict.Code);

        // La fila trae las cuatro, y no las tres que muestra la pantalla: sin todas, «dejalo solo en Ventas» quedaría a medias.
        var listed = Assert.Single(await RowsAsync("org_forms_v1", new { page = 1, pageSize = 10, folderId = root }));
        Assert.Equal((4, 4, Version(second)),
            (listed.GetProperty("folders").GetArrayLength(), listed.GetProperty("folderCount").GetInt32(), FoldersVersion(listed)));

        var placed = await CallAsync("formcatalogs_folders_assign_v1", new { target = Id(catalog), version = FoldersVersion(catalog), folders = new[] { root } });
        var emptied = await CallAsync("formcatalogs_folders_assign_v1",
            new { target = Id(catalog), version = Version(placed), folders = new[] { new { op = "remove", value = root } } });
        Assert.Equal((0, FoldersVersion(catalog)), (emptied.GetProperty("folderIds").GetArrayLength(), Version(emptied)));

        var places = await RowsAsync("org_form_folder_menu_v1", new { search = "remito" });
        Assert.Equal(["Archivo", "Despacho", "Operaciones", "Ventas"], places.Select(place => place.GetProperty("folderName").GetString()!).Order(StringComparer.Ordinal));

        // Sale al primer nivel, cambia de nombre y pierde el formulario, cada paso con la versión que devolvió el anterior.
        var moved = await CallAsync("formfolders_move_v1", new { target = dispatch, version = Version(await FolderAsync(dispatch)), parentFolder = "" });
        var renamed = await CallAsync("formfolders_edit_v1", new { target = dispatch, version = Version(moved), name = "Despachos" });
        await CallAsync("formfolders_forms_assign_v1",
            new { target = dispatch, version = Version(renamed), forms = new[] { new { op = "remove", value = Id(form) } } });
        var after = await FolderAsync(dispatch);
        Assert.Equal((JsonValueKind.Null, "Despachos", 0),
            (after.GetProperty("parentFolderId").ValueKind, after.GetProperty("name").GetString()!, after.GetProperty("formCount").GetInt32()));

        // Borra lo que leyó: se van la carpeta y su subcarpeta, y el formulario queda en las otras dos.
        var removing = await FolderAsync(root);
        Assert.Equal((1, 1, 0), (removing.GetProperty("subfolderCount").GetInt32(), removing.GetProperty("formCount").GetInt32(), removing.GetProperty("catalogCount").GetInt32()));
        Assert.True((await CallAsync("formfolders_remove_v1", new { target = root, version = Version(removing) })).GetProperty("removed").GetBoolean());
        Assert.Equal(["Archivo", "Despachos", "Ventas"], (await RowsAsync("org_form_folders_v1", new { page = 1, pageSize = 10 })).Select(row => row.GetProperty("name").GetString()!));
        Assert.Equal(2, Assert.Single(await RowsAsync("org_forms_v1", new { page = 1, pageSize = 10 })).GetProperty("folderCount").GetInt32());

        // Con clave o sin ella, cada cambio dice que llegó por MCP, y la pantalla lo filtra.
        var audited = await client.GetFromJsonAsync<JsonElement>("/api/organization/audit?period=all&channel=Mcp&limit=50", Ct);
        var movements = audited.GetProperty("items").EnumerateArray().ToArray();
        Assert.True(movements.Length >= 9, $"{movements.Length}");
        Assert.All(movements, row => Assert.Equal(("Integration", "Mcp", "por MCP"),
            (row.GetProperty("actorKind").GetString(), row.GetProperty("channel").GetString(), row.GetProperty("channelText").GetString())));

        Task<JsonElement> CallAsync(string tool, object arguments) => McpTestData.ReadAsync(mcp, token, tool, arguments);

        async Task<JsonElement[]> RowsAsync(string tool, object arguments) =>
            [.. (await CallAsync(tool, arguments)).GetProperty("value").GetProperty("items").EnumerateArray()];

        async Task<JsonElement> FolderAsync(Guid folderId) => (await CallAsync("org_form_folder_v1", new { folderId })).GetProperty("value");

        async Task<Guid> CreateAsync(string name, Guid? parent = null)
        {
            var arguments = new Dictionary<string, object> { ["name"] = name, ["idempotencyKey"] = Guid.NewGuid() };
            if (parent is { } parentFolder) arguments["parentFolder"] = parentFolder;
            return Id(await CallAsync("formfolders_create_v1", arguments));
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_key_taken_over_by_another_copy_creates_one_folder_and_both_calls_get_it(bool slowSavesFirst)
    {
        var (owner, _, _) = await BusinessAsync("Clave retomada por MCP");
        using var client = owner;
        var token = await McpTestData.IssueAsync(owner, Permissions.Forms.Manage);
        using var slow = new HeldActionWriters(factory);
        using var taker = new HeldActionWriters(factory);
        using var first = McpTestData.Client(slow.Host);
        using var second = McpTestData.Client(taker.Host);
        var create = new { name = "Operaciones", idempotencyKey = Guid.NewGuid() };

        var slowCall = McpTestData.ReadAsync(first, token, "formfolders_create_v1", create);
        await slow.ReachedAsync();
        await HeldActionWriters.AgeReservationAsync(factory, create.idempotencyKey);
        var takerCall = McpTestData.ReadAsync(second, token, "formfolders_create_v1", create);
        await taker.ReachedAsync();
        var (winner, winnerCall, loser, loserCall) = slowSavesFirst ? (slow, slowCall, taker, takerCall) : (taker, takerCall, slow, slowCall);
        winner.Resume();
        var created = Id(await winnerCall);
        loser.Resume();

        Assert.Equal(created, Id(await loserCall));
        using var mcp = McpTestData.Client(factory);
        var listed = (await McpTestData.ReadAsync(mcp, token, "org_form_folders_v1", new { page = 1, pageSize = 10 })).GetProperty("value").GetProperty("items");
        Assert.Equal(created, Id(Assert.Single(listed.EnumerateArray())));
    }

    [Fact]
    public async Task Without_its_permission_a_tool_is_not_offered_and_calling_it_anyway_changes_nothing()
    {
        var (owner, organization, ownerId) = await BusinessAsync("Permisos por MCP");
        using var client = owner;
        var (formId, _, _) = await FormsTestData.SeedPublishedFormAsync(factory, organization, ownerId, "Remito", "REM", 0, StartUtc);
        var catalog = await FormsTestData.CreateManualAsync(factory, organization, "Rubros", ("A", "Servicios"));
        var folder = FormFolderTestData.IdOf(await FormFolderTestData.CreateFolderAsync(owner, "Operaciones", null, null, formId));
        var other = FormFolderTestData.IdOf(await FormFolderTestData.CreateFolderAsync(owner, "Ventas"));
        var version = await FormFolderTestData.VersionAsync(owner, folder);
        var ofForm = FormFolderTestData.VersionOf(await FormFolderTestData.AssignedAsync(owner, FormFolderTestData.FormPath(formId)));
        var ofCatalog = FormFolderTestData.VersionOf(await FormFolderTestData.AssignedAsync(owner, FormFolderTestData.CatalogPath(catalog.Id)));
        var page = new { page = 1, pageSize = 10 };
        // Cada una con argumentos que servirían: si no cambia nada es por el permiso.
        var reads = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["org_forms_v1"] = page,
            ["org_form_catalogs_v1"] = page,
            ["org_form_folders_v1"] = page,
            ["org_form_folder_menu_v1"] = new { },
            ["org_form_folder_v1"] = new { folderId = folder },
        };
        var writes = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["formfolders_create_v1"] = new { name = "Nueva", idempotencyKey = Guid.NewGuid() },
            ["formfolders_edit_v1"] = new { target = folder, version, name = "Otra" },
            ["formfolders_move_v1"] = new { target = folder, version, parentFolder = other },
            ["formfolders_forms_assign_v1"] = new { target = folder, version, forms = new[] { new { op = "remove", value = formId } } },
            ["forms_folders_assign_v1"] = new { target = formId, version = ofForm, folders = new[] { other } },
            ["formcatalogs_folders_assign_v1"] = new { target = catalog.Id, version = ofCatalog, folders = new[] { other } },
            ["formfolders_remove_v1"] = new { target = folder, version },
        };
        string[] navigate = ["org_form_folders_v1", "org_form_folder_menu_v1"];
        (string Permission, string[] Offered)[] expected =
        [
            (Permissions.Forms.Manage, [.. navigate, "org_forms_v1", "org_form_folder_v1", .. writes.Keys.Where(tool => tool != "formcatalogs_folders_assign_v1")]),
            (Permissions.Forms.Read, [.. navigate, "org_forms_v1"]),
            (Permissions.Forms.RecordsRead, navigate),
            (Permissions.Forms.RecordsCreate, navigate),
            (Permissions.Forms.ApprovalsDecide, navigate),
            (Permissions.Forms.CatalogsManage, ["org_form_folders_v1", "org_form_catalogs_v1", "formcatalogs_folders_assign_v1"]),
            (Permissions.Forms.CatalogsRead, ["org_form_folders_v1", "org_form_catalogs_v1"]),
            (Permissions.Audit.Read, []),
        ];
        using var mcp = McpTestData.Client(factory);
        var before = await StateAsync();

        foreach (var (permission, offered) in expected)
        {
            var token = await McpTestData.IssueAsync(owner, permission);
            var tools = await McpTestData.ToolsAsync(mcp, token);
            Assert.Equal(offered.Order(StringComparer.Ordinal), tools.Intersect(reads.Keys.Concat(writes.Keys)).Order(StringComparer.Ordinal));
            foreach (var (tool, arguments) in reads.Where(read => offered.Contains(read.Key)))
                await McpTestData.ReadAsync(mcp, token, tool, arguments);
            foreach (var (tool, arguments) in reads.Concat(writes).Where(call => !offered.Contains(call.Key)))
                Assert.True((await McpTestData.CallAsync(mcp, token, tool, arguments)).TryGetProperty("error", out _), $"{permission}: {tool}");
        }

        Assert.Equal(before, await StateAsync());

        async Task<string[]> StateAsync() =>
        [
            await owner.GetStringAsync($"{FormFolderTestData.Folders}/options?pageSize=50", Ct),
            await owner.GetStringAsync($"{FormFolderTestData.Folders}/{folder:D}", Ct),
            await owner.GetStringAsync($"{FormFolderTestData.FormPath(formId)}/folders", Ct),
            await owner.GetStringAsync($"{FormFolderTestData.CatalogPath(catalog.Id)}/folders", Ct),
        ];
    }

    [Fact]
    public async Task Names_are_cleaned_before_checking_them_so_no_twin_nameless_or_oversized_folder_gets_in()
    {
        var (owner, _, _) = await BusinessAsync("Textos por MCP");
        using var client = owner;
        await FormFolderTestData.CreateFolderAsync(owner, "Ventas");
        var token = await McpTestData.IssueAsync(owner, Permissions.Forms.Manage);
        using var mcp = McpTestData.Client(factory);
        var key = Guid.NewGuid();

        await RejectedAsync("Ventas\u200B", Guid.NewGuid(), FormFolderErrors.NameTakenCode);
        await RejectedAsync("\u200B\u200B", Guid.NewGuid(), ValidationError.ErrorCode);
        // Cada una de estas letras ocupa dos lugares una vez normalizada: 80 no entran en 80.
        await RejectedAsync(new string('\u0958', 80), key, ValidationError.ErrorCode);

        // Un pedido rechazado no se queda con su clave.
        var saved = await McpTestData.ReadAsync(mcp, token, "formfolders_create_v1", new { name = "\u200BCompras ", idempotencyKey = key });
        Assert.Equal("Compras", saved.GetProperty("name").GetString());

        async Task RejectedAsync(string name, Guid idempotencyKey, string code)
        {
            var error = await McpTestData.RejectedAsync(mcp, token, "formfolders_create_v1", new { name, idempotencyKey }, code);
            Assert.Equal(["name"], error.GetProperty("errors").EnumerateObject().Select(field => field.Name));
        }
    }

    [Fact]
    public async Task A_request_that_forgets_the_destination_or_contradicts_itself_says_where_and_changes_nothing()
    {
        var (owner, organization, _) = await BusinessAsync("Pedidos confusos por MCP");
        using var client = owner;
        var catalog = await FormsTestData.CreateManualAsync(factory, organization, "Rubros", ("A", "Servicios"));
        var formId = FormFolderTestData.IdOf(await FormFolderTestData.CreateDraftFormAsync(owner, "Pedido"));
        var root = FormFolderTestData.IdOf(await FormFolderTestData.CreateFolderAsync(owner, "RRHH"));
        var folder = await FormFolderTestData.CreateFolderAsync(owner, "Licencias", root);
        var (target, version) = (FormFolderTestData.IdOf(folder), FormFolderTestData.VersionOf(folder));
        var token = await McpTestData.IssueAsync(owner, Permissions.Forms.Manage, Permissions.Forms.CatalogsManage);
        using var mcp = McpTestData.Client(factory);
        var before = (await FormFolderTestData.DetailAsync(owner, target)).GetRawText();

        await RejectedAsync("formfolders_move_v1", new { target, version }, "parentFolder");
        await RejectedAsync("formfolders_move_v1", new { target, version, icon = "🌴" }, "parentFolder");
        await RejectedAsync("formfolders_forms_assign_v1", new { target, version, forms = AddAndRemove(formId) }, "forms.1");
        await RejectedAsync("forms_folders_assign_v1", new { target = formId, version = await UnassignedAsync(FormFolderTestData.FormPath(formId)), folders = AddAndRemove(target) }, "folders.1");
        await RejectedAsync("formcatalogs_folders_assign_v1",
            new { target = catalog.Id, version = await UnassignedAsync(FormFolderTestData.CatalogPath(catalog.Id)), folders = AddAndRemove(target) }, "folders.1");

        Assert.Equal(before, (await FormFolderTestData.DetailAsync(owner, target)).GetRawText());

        async Task RejectedAsync(string tool, object arguments, string field)
        {
            var error = await McpTestData.RejectedAsync(mcp, token, tool, arguments, ValidationError.ErrorCode);
            Assert.Equal([field], error.GetProperty("errors").EnumerateObject().Select(entry => entry.Name));
        }

        async Task<uint> UnassignedAsync(string element) => FormFolderTestData.VersionOf(await FormFolderTestData.AssignedAsync(owner, element));

        static object[] AddAndRemove(Guid value) => [new { op = "add", value }, new { op = "remove", value }];
    }

    [Fact]
    public async Task Help_lists_every_article_the_credential_can_read_and_none_it_cannot()
    {
        var (owner, _, _) = await BusinessAsync("Ayuda por MCP");
        using var client = owner;
        using var mcp = McpTestData.Client(factory);
        var token = await McpTestData.IssueAsync(owner, Permissions.Audit.Read, Permissions.Companies.Read, Permissions.Roles.Read, Permissions.Users.Read,
            Permissions.Forms.Manage);
        // Diseñar incluye leer. El módulo Asistente no está habilitado en esta organización.
        string[] topics = ["business.audit", "business.brand", "business.companies", "business.home", "business.roles", "business.users",
            "forms.detail", "forms.folders", "forms.library", "forms.new", "forms.settings"];

        Assert.Equal(topics.Select(topic => "help://" + topic), await McpTestData.ResourcesAsync(mcp, token));
        var asked = await McpTestData.ReadAsync(mcp, token, "org_help_v1", new { });
        Assert.Equal(topics, Topics(asked));
        Assert.Empty(asked.GetProperty("articles").EnumerateArray());
        var guide = await McpTestData.ReadAsync(mcp, token, "org_help_v1", new { topicKey = "forms.folders", language = "es" });
        Assert.Contains("dos niveles", Assert.Single(guide.GetProperty("articles").EnumerateArray()).GetProperty("text").GetString()!, StringComparison.Ordinal);

        // La guía de carpetas le llega a quien usa carpetas, también por los catálogos, y no a quien solo audita.
        var catalogs = await McpTestData.IssueAsync(owner, Permissions.Forms.CatalogsManage);
        Assert.Equal(["help://business.brand", "help://business.home", "help://forms.catalogs", "help://forms.catalogs.new", "help://forms.folders"],
            await McpTestData.ResourcesAsync(mcp, catalogs));
        var auditor = await McpTestData.IssueAsync(owner, Permissions.Audit.Read);
        Assert.Equal(["help://business.audit", "help://business.brand", "help://business.home"], await McpTestData.ResourcesAsync(mcp, auditor));
        Assert.Equal(["business.audit", "business.brand", "business.home"], Topics(await McpTestData.ReadAsync(mcp, auditor, "org_help_v1", new { topicKey = "forms.folders" })));
        Assert.True((await McpTestData.RpcAsync(mcp, auditor, "resources/read", new { uri = "help://forms.folders" })).TryGetProperty("error", out _));

        static string[] Topics(JsonElement answer) => [.. answer.GetProperty("topics").EnumerateArray().Select(topic => topic.GetProperty("topicKey").GetString()!)];
    }

    [Fact]
    public async Task Tool_annotations_distinguish_reads_removals_and_fields_with_external_text()
    {
        var (owner, _, _) = await BusinessAsync("Avisos de herramientas");
        using var client = owner;
        using var mcp = McpTestData.Client(factory);
        var (id, token) = await McpTestData.IssueWithIdAsync(owner, Permissions.Forms.Manage, Permissions.Forms.RecordsRead);
        var tools = (await McpTestData.RpcAsync(mcp, token, "tools/list", new { })).GetProperty("result")
            .GetProperty("tools").EnumerateArray().ToDictionary(tool => tool.GetProperty("name").GetString()!, StringComparer.Ordinal);
        var read = tools["org_form_record_v1"];
        Assert.True(read.GetProperty("annotations").GetProperty("readOnlyHint").GetBoolean());
        Assert.False(read.GetProperty("annotations").GetProperty("destructiveHint").GetBoolean());
        Assert.Contains(read.GetProperty("_meta").GetProperty("externalText").EnumerateArray(), path => path.GetString() == "values");
        Assert.True(tools["formfolders_remove_v1"].GetProperty("annotations").GetProperty("destructiveHint").GetBoolean());
        Assert.False(tools["formfolders_create_v1"].GetProperty("annotations").GetProperty("readOnlyHint").GetBoolean());
        Assert.False(tools["submit_feedback_v1"].GetProperty("annotations").GetProperty("readOnlyHint").GetBoolean());
        Assert.True(tools["org_help_v1"].GetProperty("annotations").GetProperty("readOnlyHint").GetBoolean());
        using var response = await client.GetAsync($"/api/organization/integrations/tools?credentialId={id}", TestContext.Current.CancellationToken);
        var preview = JsonSerializer.Deserialize<JsonElement>(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        var rows = preview.GetProperty("tools").EnumerateArray().Where(row => row.GetProperty("visible").GetBoolean());
        foreach (var row in rows)
        {
            var advertised = tools[row.GetProperty("name").GetString()!];
            Assert.Equal(!row.GetProperty("saves").GetBoolean(), advertised.GetProperty("annotations").GetProperty("readOnlyHint").GetBoolean());
            Assert.Equal(row.GetProperty("readsThirdPartyText").GetBoolean(), advertised.TryGetProperty("_meta", out var meta)
                && meta.TryGetProperty("externalText", out _));
        }
    }

    [Fact]
    public async Task Help_discovery_search_and_direct_reads_enforce_the_same_actor_and_modules()
    {
        var (owner, organization, _) = await BusinessAsync("Alcance de ayuda por MCP");
        using var client = owner;
        using var mcp = McpTestData.Client(factory);
        var token = await McpTestData.IssueAsync(owner, Permissions.Forms.Manage);
        var visible = await McpTestData.ResourcesAsync(mcp, token);
        Assert.Contains("help://forms.detail", visible);
        foreach (var topic in new[] { "business.account", "identity.more", "identity.notices", "integrations.list",
            "platform.jobs", "forms.missing", "forms.records" })
        {
            Assert.DoesNotContain("help://" + topic, visible);
            var result = await McpTestData.ReadAsync(mcp, token, "org_help_v1", new { topicKey = topic });
            Assert.Empty(result.GetProperty("articles").EnumerateArray());
            Assert.DoesNotContain(result.GetProperty("topics").EnumerateArray(), row => row.GetProperty("topicKey").GetString() == topic);
            var resource = await McpTestData.RpcAsync(mcp, token, "resources/read", new { uri = "help://" + topic });
            Assert.True(resource.TryGetProperty("error", out _));
        }
        var search = await McpTestData.ReadAsync(mcp, token, "org_help_v1", new { search = "Mi cuenta" });
        Assert.DoesNotContain(search.GetProperty("articles").EnumerateArray(),
            row => row.GetProperty("topicKey").GetString() == "business.account");

        await FormsTestData.EnableAsync(factory, organization, "assistant");
        Assert.Contains("help://forms.missing", await McpTestData.ResourcesAsync(mcp, token));
        var enabled = await McpTestData.RpcAsync(mcp, token, "resources/read", new { uri = "help://forms.missing" });
        Assert.True(enabled.TryGetProperty("result", out _));
    }

    [Fact]
    public async Task With_the_module_off_neither_the_tools_nor_the_guide_are_there_even_with_the_permissions()
    {
        using var owner = McpTestData.Client(factory);
        var person = await AccountJourney.RegisterAsync(factory, owner, Ct);
        var organization = await OrganizationJourney.StageAsync(factory, person, "MCP sin Formularios", Ct);
        await McpTestData.EnableAsync(factory, organization);
        await AccountJourney.AuthorizeAsync(owner, "business", Ct, organization);
        var token = await McpTestData.IssueAsync(owner, Permissions.Forms.Manage, Permissions.Forms.CatalogsManage);
        using var mcp = McpTestData.Client(factory);

        Assert.DoesNotContain(await McpTestData.ToolsAsync(mcp, token), tool => tool.Contains("form", StringComparison.Ordinal));
        Assert.DoesNotContain("help://forms.folders", await McpTestData.ResourcesAsync(mcp, token));
        Assert.True((await McpTestData.RpcAsync(mcp, token, "resources/read", new { uri = "help://forms.folders" })).TryGetProperty("error", out _));
    }

    private async Task<(HttpClient Owner, Guid Organization, Guid OwnerId)> BusinessAsync(string name)
    {
        var business = await FormsTestData.BusinessAsync(factory, name);
        await McpTestData.EnableAsync(factory, business.TenantId);
        return business;
    }

    private static Guid Id(JsonElement row) => row.GetProperty("id").GetGuid();

    private static uint Version(JsonElement body) => body.GetProperty("version").GetUInt32();

    private static uint FoldersVersion(JsonElement row) => row.GetProperty("foldersVersion").GetUInt32();
}

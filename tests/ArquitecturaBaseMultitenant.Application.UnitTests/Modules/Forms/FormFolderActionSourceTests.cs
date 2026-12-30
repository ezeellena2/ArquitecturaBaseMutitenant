using System.Globalization;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Resources;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Validation;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Forms;

/// <summary>
/// Qué carpeta, formulario o catálogo toma una propuesta y qué muestra antes de confirmar. Ante la duda pregunta: nunca elige una.
/// </summary>
public sealed class FormFolderActionSourceTests
{
    private const string Target = "target";
    private static readonly DateTime NowUtc = new(2026, 12, 25, 12, 0, 0, DateTimeKind.Utc);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Create_resolves_parent_and_rejects_invalid_emoji()
    {
        var root = Folder("Ventas");
        var world = new World { Folders = [root] };

        var valid = await ResolveAsync(world, FormFolderActionSource.CreateId, null, Name("Presupuestos"), Parent("Ventas"), Icon("🧾"));

        var request = Assert.IsType<CreateFormFolderRequest>(await PreparedAsync(world, valid));
        Assert.Equal("Presupuestos", request.Name);
        Assert.Equal(root.Id, request.ParentFolderId);
        Assert.Equal("🧾", request.Icon);

        var badEmoji = await ResolveAsync(world, FormFolderActionSource.CreateId, null, Name("Presupuestos"), Icon("not-an-emoji"));
        AssertRejected(badEmoji, FormFolderActionSource.IconField, FormFolderErrors.IconInvalidCode);
    }

    [Fact]
    public async Task Move_and_remove_reject_system_folders()
    {
        var world = new World { Folders = [Folder("ARCA", systemKey: "arca")] };

        AssertRejected(await ResolveAsync(world, FormFolderActionSource.MoveId, "ARCA"), Target, FormFolderErrors.SystemProtectedCode);
        AssertRejected(await ResolveAsync(world, FormFolderActionSource.RemoveId, "ARCA"), Target, FormFolderErrors.SystemProtectedCode);
    }

    [Fact]
    public async Task Catalog_folders_assign_marks_request_as_catalog_and_computes_revision()
    {
        var catalogId = Guid.NewGuid();
        var (current, added) = (Folder("Finanzas"), Folder("Ventas"));
        var world = new World { Folders = [current, added], Catalogs = new() { [catalogId] = "Sucursales" }, Assigned = [current.Id] };

        var resolved = await world.Source().ResolveAsync(new AssistantActionDraft(Action(FormFolderActionSource.CatalogFoldersId), null,
            [Input(FormFolderActionSource.FoldersField, new[] { Op("add", added.Id), Op("remove", current.Id) })])
        { TargetId = catalogId, RequireExactReferences = true }, Ct);

        Assert.True(resolved.IsSuccess);
        var seen = FormFolderMembershipRevision.ToVersion([current.Id]);
        Assert.Equal(seen, resolved.Value.BaseVersion);

        var stale = await SaveAsync(world, resolved.Value, FormFolderMembershipRevision.ToVersion([]));
        Assert.Equal(RequestErrors.ConcurrencyConflict, stale.Error);

        var prepared = await SaveAsync(world, resolved.Value, seen);
        Assert.True(prepared.IsSuccess);
        var request = Assert.IsType<UpdateAssignedFoldersRequest>(prepared.Value.Request);
        Assert.True(request.IsCatalog);
        Assert.Equal(catalogId, request.TargetId);
        Assert.Equal([added.Id], request.FolderIds);
        Assert.Equal(FormFolderMembershipRevision.Compute([current.Id]), request.Revision);
    }

    [Theory]
    [InlineData("2025", FormFolderErrors.AmbiguousCode)]
    [InlineData("Venta", FormFolderErrors.AmbiguousCode)]
    [InlineData("Depósito", FormFolderErrors.NotFoundCode)]
    public async Task A_folder_target_that_is_not_clear_goes_back_to_ask_instead_of_choosing_one(string target, string code) =>
        AssertRejected(await ResolveAsync(HomonymousFolders(), FormFolderActionSource.RemoveId, target), Target, code);

    [Theory]
    [InlineData("ventas", "Ventas")]
    [InlineData("mayorista", "Ventas mayoristas")]
    [InlineData("Compras / 2025", "Compras / 2025")]
    public async Task A_folder_target_with_a_single_match_is_the_one_shown(string target, string shown)
    {
        var world = HomonymousFolders();

        var resolved = await ResolveAsync(world, FormFolderActionSource.RemoveId, target);

        Assert.Equal(shown, (await ReviewedAsync(world, resolved)).Target!.Label);
    }

    [Fact]
    public async Task The_identifier_read_in_a_listing_tells_apart_two_folders_with_the_same_name()
    {
        var world = HomonymousFolders();
        var second = world.Folders[4];

        var resolved = await ResolveAsync(world, FormFolderActionSource.RemoveId, second.Id.ToString("D"));

        Assert.Equal(second.Id, resolved.Value.TargetId);
        AssertRejected(await ResolveAsync(world, FormFolderActionSource.RemoveId, Guid.NewGuid().ToString("D")), Target, FormFolderErrors.NotFoundCode);
    }

    [Theory]
    [InlineData(FormFolderActionSource.FormFoldersId, FormDefinitionErrors.AmbiguousCode)]
    [InlineData(FormFolderActionSource.CatalogFoldersId, FormCatalogErrors.AmbiguousCode)]
    public async Task A_form_or_a_catalog_with_several_similar_names_is_not_chosen_as_the_target(string action, string code)
    {
        Dictionary<Guid, string> names = new() { [Guid.NewGuid()] = "Pedido", [Guid.NewGuid()] = "Pedido mayorista", [Guid.NewGuid()] = "Pedido minorista" };
        var world = new World { Folders = [Folder("Ventas")], Forms = names, Catalogs = names };
        var folders = Input(FormFolderActionSource.FoldersField, new[] { "Ventas" });

        AssertRejected(await ResolveAsync(world, action, "Pedido m", folders), Target, code);
        var exact = await ResolveAsync(world, action, "pedido", folders);

        Assert.Equal(names.Single(row => row.Value == "Pedido").Key, exact.Value.TargetId);
    }

    [Fact]
    public async Task Moving_without_saying_where_is_rejected_and_an_empty_destination_is_the_top_level()
    {
        var root = Folder("RRHH");
        var world = new World { Folders = [root, Folder("Licencias", root)] };

        AssertRejected(await ResolveAsync(world, FormFolderActionSource.MoveId, "Licencias"),
            FormFolderActionSource.ParentFolderField, ValidationError.ErrorCode);
        AssertRejected(await ResolveAsync(world, FormFolderActionSource.MoveId, "Licencias", Icon("📁")),
            FormFolderActionSource.ParentFolderField, ValidationError.ErrorCode);

        var moved = await ResolveAsync(world, FormFolderActionSource.MoveId, "Licencias", Parent(""));

        Assert.Null(Assert.IsType<MoveFormFolderRequest>(await PreparedAsync(world, moved)).ParentFolderId);
        var destination = Assert.Single((await ReviewedAsync(world, moved)).Values);
        Assert.Equal("RRHH", destination.Before);
        Assert.Equal((FormsTexts.Get("Action.formfolders.TopLevel"), JsonValueKind.Null), (destination.Label!, destination.Value.ValueKind));
    }

    [Fact]
    public async Task A_move_the_route_would_reject_goes_back_before_the_person_confirms_it()
    {
        var (root, other) = (Folder("RRHH"), Folder("Ventas"));
        var world = new World { Folders = [root, Folder("Licencias", root), other] };

        await AssertImpossibleAsync("Ventas", "Ventas", FormFolderErrors.CannotMoveIntoSelfCode);
        await AssertImpossibleAsync("RRHH", "Ventas", FormFolderErrors.HasSubfoldersCode);
        AssertRejected(await ResolveAsync(world, FormFolderActionSource.MoveId, "Ventas", Parent("Licencias")),
            FormFolderActionSource.ParentFolderField, FormFolderErrors.MaxDepthExceededCode);

        async Task AssertImpossibleAsync(string target, string parent, string code)
        {
            var resolved = await ResolveAsync(world, FormFolderActionSource.MoveId, target, Parent(parent));
            var inChat = await ((IAssistantActionSource)world.Source()).ValidateAsync(resolved.Value, Ct);
            AssertRejected(inChat, FormFolderActionSource.ParentFolderField, code);
            Assert.Equal(code, (await SaveAsync(world, resolved.Value, null)).Error.Code);
        }
    }

    [Theory]
    [InlineData("es-AR", "2 subcarpetas, 5 formularios y 1 catálogo. Los formularios y los catálogos se conservan.")]
    [InlineData("en-US", "2 subfolders, 5 forms, and 1 catalog. Forms and catalogs are kept.")]
    public async Task Removing_a_folder_shows_exactly_what_it_affects(string culture, string expected)
    {
        var world = new World { Folders = [Folder("Operaciones")], Counts = new FormFolderCountsRow(2, 5, 1, 3, 1) };
        var previous = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);

            var review = await ReviewedAsync(world, await ResolveAsync(world, FormFolderActionSource.RemoveId, "Operaciones"));

            Assert.Equal(expected, review.Target!.Detail);
        }
        finally { CultureInfo.CurrentUICulture = previous; }
    }

    [Fact]
    public async Task A_child_folder_keeps_the_parent_version_used_in_its_label()
    {
        var parent = Folder("Compras");
        var child = Folder("2025", parent);
        var world = new World { Folders = [parent, child] };
        var resolved = await ResolveAsync(world, FormFolderActionSource.RemoveId, "Compras / 2025");
        var review = await ReviewedAsync(world, resolved);
        Assert.Equal(new AssistantActionReference("folder", parent.Id, parent.Version), Assert.Single(resolved.Value.References));
        Assert.Equal(resolved.Value.References, review.References);

        var changed = new World { Folders = [parent with { Name = "Pedidos", Version = 2 }, child] };
        var current = await ReviewedAsync(changed, resolved);
        Assert.Equal("Pedidos / 2025", current.Target!.Label);
        Assert.Equal(review.Target!.Version, current.Target.Version);
        Assert.Equal(new AssistantActionReference("folder", parent.Id, 2), Assert.Single(current.References));
    }

    [Fact]
    public async Task Fifty_forms_by_identifier_take_one_read_to_resolve_and_one_to_review()
    {
        var forms = Enumerable.Range(1, 50).ToDictionary(_ => Guid.NewGuid(), number => $"Formulario {number}");
        var world = new World { Folders = [Folder("Ventas")], Forms = forms };

        var resolved = await ResolveAsync(world, FormFolderActionSource.FolderFormsId, "Ventas", Forms(forms.Keys));

        Assert.True(resolved.IsSuccess);
        Assert.Equal((1, 0), (world.NameReads, world.FormReads));
        var review = await ReviewedAsync(world, resolved);
        Assert.Equal((2, 0), (world.NameReads, world.FormReads));
        Assert.Equal(forms.Keys.Select(id => new AssistantActionReference("form", id, 17)), resolved.Value.References);
        Assert.Equal(resolved.Value.References, review.References);
        Assert.Equal(forms.Select(form => (form.Key, form.Value)),
            review.Values.Select(value => (value.Value.GetProperty("id").GetGuid(), value.Label!)));
        Assert.All(review.Values, value => Assert.Equal("add", value.Value.GetProperty("op").GetString()));
    }

    [Fact]
    public async Task An_unknown_form_is_rejected_in_its_place_of_the_list()
    {
        var known = Guid.NewGuid();
        var world = new World { Folders = [Folder("Ventas")], Forms = new() { [known] = "Pedido" } };

        var resolved = await ResolveAsync(world, FormFolderActionSource.FolderFormsId, "Ventas", Forms([known, Guid.NewGuid()]));

        AssertRejected(resolved, "forms.1", FormDefinitionErrors.NotFoundCode);
    }

    [Theory]
    [InlineData(FormFolderActionSource.FolderFormsId, FormFolderActionSource.FormsField)]
    [InlineData(FormFolderActionSource.FormFoldersId, FormFolderActionSource.FoldersField)]
    [InlineData(FormFolderActionSource.CatalogFoldersId, FormFolderActionSource.FoldersField)]
    public async Task Adding_and_removing_the_same_element_is_rejected_and_repeating_an_operation_counts_once(string action, string field)
    {
        var elementId = Guid.NewGuid();
        var folder = Folder("Ventas");
        var world = new World { Folders = [folder], Forms = new() { [elementId] = "Pedido" }, Catalogs = new() { [elementId] = "Pedido" } };
        var target = action == FormFolderActionSource.FolderFormsId ? "Ventas" : "Pedido";
        var id = action == FormFolderActionSource.FolderFormsId ? elementId : folder.Id;

        AssertRejected(await ResolveAsync(world, action, target, Input(field, new[] { Op("add", id), Op("remove", id) })), field + ".1", ValidationError.ErrorCode);
        AssertRejected(await ResolveAsync(world, action, target, Input(field, Array.Empty<string>())), field, ValidationError.ErrorCode);
        AssertRejected(await ResolveAsync(world, action, target), field, ValidationError.ErrorCode);

        var repeated = await ResolveAsync(world, action, target, Input(field, new[] { Op("remove", id), Op("remove", id) }));
        var shown = Assert.Single((await ReviewedAsync(world, repeated)).Values);
        Assert.False(string.IsNullOrWhiteSpace(shown.Before));
        Assert.Equal(("remove", id), (shown.Value.GetProperty("op").GetString()!, shown.Value.GetProperty("id").GetGuid()));
    }

    private static World HomonymousFolders()
    {
        var (sales, purchases) = (Folder("Ventas"), Folder("Compras"));
        return new World { Folders = [sales, Folder("Ventas mayoristas"), purchases, Folder("2025", sales), Folder("2025", purchases)] };
    }

    private static FormFolderMetaRow Folder(string name, FormFolderMetaRow? parent = null, string? systemKey = null) =>
        new(Guid.NewGuid(), parent?.Id, name, "📁", systemKey, 1);

    private static AssistantActionDefinition Action(string id) => FormFolderActionSource.Actions.Single(action => action.Id == id);

    private static AssistantActionInput Input(string field, object value) => new(field, JsonSerializer.SerializeToElement(value));

    private static AssistantActionInput Name(string value) => Input(FormFolderActionSource.NameField, value);

    private static AssistantActionInput Icon(string value) => Input(FormFolderActionSource.IconField, value);

    private static AssistantActionInput Parent(string value) => Input(FormFolderActionSource.ParentFolderField, value);

    private static AssistantActionInput Forms(IEnumerable<Guid> ids) =>
        Input(FormFolderActionSource.FormsField, ids.Select(id => id.ToString("D")).ToArray());

    private static object Op(string op, Guid id) => new { op, value = id.ToString("D") };

    private static Task<Result<AssistantActionResolution>> ResolveAsync(World world, string action, string? target, params AssistantActionInput[] values) =>
        world.Source().ResolveAsync(new AssistantActionDraft(Action(action), target, values), Ct);

    private static async Task<AssistantActionReview> ReviewedAsync(World world, Result<AssistantActionResolution> resolved)
    {
        Assert.True(resolved.IsSuccess, resolved.IsFailure ? resolved.Error.Code : null);
        var review = await world.Source().ReviewAsync(resolved.Value, Ct);
        Assert.True(review.IsSuccess, review.IsFailure ? review.Error.Code : null);
        return review.Value;
    }

    private static Task<Result<AssistantActionSaveRequest>> SaveAsync(World world, AssistantActionResolution resolution, uint? version) =>
        ((IAssistantActionSaveSource)world.Source()).ValidateAsync(resolution, version, Ct);

    private static async Task<object> PreparedAsync(World world, Result<AssistantActionResolution> resolved)
    {
        Assert.True(resolved.IsSuccess, resolved.IsFailure ? resolved.Error.Code : null);
        var prepared = await SaveAsync(world, resolved.Value, null);
        Assert.True(prepared.IsSuccess, prepared.IsFailure ? prepared.Error.Code : null);
        return prepared.Value.Request;
    }

    private static void AssertRejected(Result result, string path, string code)
    {
        var (field, codes) = Assert.Single(Assert.IsType<ValidationError>(result.Error).Errors);
        Assert.Equal((path, code), (field, Assert.Single(codes)));
    }

    /// <summary>Lo que hay guardado y cuántas veces se leyó. Una lectura que la prueba no espera falla.</summary>
    private sealed class World
    {
        internal IReadOnlyList<FormFolderMetaRow> Folders { get; init; } = [];
        internal Dictionary<Guid, string> Forms { get; init; } = [];
        internal Dictionary<Guid, string> Catalogs { get; init; } = [];
        internal IReadOnlyList<Guid> Assigned { get; init; } = [];
        internal FormFolderCountsRow? Counts { get; init; } = new(0, 0, 0, 0, 0);
        internal int NameReads { get; private set; }
        internal int FormReads { get; private set; }

        internal FormFolderActionSource Source() => new(FolderReader(), FormReader(), CatalogReader(),
            [new CreateFormFolderRequestValidator()],
            [new UpdateFormFolderRequestValidator()],
            [new MoveFormFolderRequestValidator()],
            [new UpdateFormFolderFormsRequestValidator()],
            [new UpdateAssignedFoldersRequestValidator()]);

        private IFormFolderReader FolderReader() => InterfaceStub.Of<IFormFolderReader>(new()
        {
            [nameof(IFormFolderReader.ListAllMetaAsync)] = _ => Task.FromResult(Folders),
            [nameof(IFormFolderReader.FindDetailCountsAsync)] = _ => Task.FromResult(Counts),
            [nameof(IFormFolderReader.ListFolderIdsForFormAsync)] = _ => Task.FromResult<IReadOnlyList<Guid>?>(Assigned),
            [nameof(IFormFolderReader.ListFormBadgesAsync)] = _ => Task.FromResult<IReadOnlyDictionary<Guid, FormFolderBadgesRow>>(
                Forms.Keys.ToDictionary(id => id, _ => new FormFolderBadgesRow([], 0))),
            [nameof(IFormFolderReader.ListFolderIdsForCatalogAsync)] = _ => Task.FromResult<IReadOnlyList<Guid>?>(Assigned),
        });

        private IFormReader FormReader() => InterfaceStub.Of<IFormReader>(new()
        {
            [nameof(IFormReader.ListAsync)] = arguments => Task.FromResult(Search(Forms, (ListFormsRequest)arguments[0]!, (id, name) =>
                new FormSummaryResponse(id, name, "PED", FormAudience.Employees, FormStatus.Draft, 1, NowUtc, null, null, null, null, null, null, false, null, null))),
            [nameof(IFormReader.ListActionReferencesAsync)] = arguments =>
            {
                NameReads++;
                return Task.FromResult<IReadOnlyDictionary<Guid, FormActionReferenceRow>>(((IReadOnlyCollection<Guid>)arguments[0]!)
                    .Where(Forms.ContainsKey).Distinct().ToDictionary(id => id, id => new FormActionReferenceRow(id, Forms[id], 17)));
            },
            [nameof(IFormReader.FindAsync)] = arguments =>
            {
                FormReads++;
                var id = (Guid)arguments[0]!;
                return Task.FromResult(Forms.TryGetValue(id, out var name)
                    ? new FormStoredDetailRow(id, name, "PED", false, FormAudience.Employees, "{}", null, null, NowUtc, null, 1, null, null, 0)
                    : null);
            },
        });

        private IFormCatalogReader CatalogReader() => InterfaceStub.Of<IFormCatalogReader>(new()
        {
            [nameof(IFormCatalogReader.ListAsync)] = arguments => Task.FromResult(Search(Catalogs, (ListFormCatalogsRequest)arguments[0]!, Catalog)),
            [nameof(IFormCatalogReader.FindAsync)] = arguments => Task.FromResult(
                Catalogs.TryGetValue((Guid)arguments[0]!, out var name) ? Catalog((Guid)arguments[0]!, name) : null),
        });

        private static FormCatalogStoredRow Catalog(Guid id, string name) =>
            new(id, name, null, FormCatalogSource.Manual, FormCatalogValueType.Text, null, true, 1, 1, NowUtc, null, 5);

        private static PagedResult<T> Search<T>(Dictionary<Guid, string> rows, PagedRequest request, Func<Guid, string, T> map) => PagedResult.Slice(
            rows.Where(row => row.Value.Contains(request.Search!, StringComparison.OrdinalIgnoreCase)).Select(row => map(row.Key, row.Value)).ToArray(), request);
    }
}

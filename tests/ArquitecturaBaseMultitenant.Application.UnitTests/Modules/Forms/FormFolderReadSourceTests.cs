using System.Reflection;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Forms;

/// <summary>
/// Las carpetas llegan al Asistente de a páginas y a MCP enteras, y un filtro que quien pide no puede usar vuelve con su motivo.
/// </summary>
public sealed class FormFolderReadSourceTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("""{"page":1,"pageSize":10,"rootsOnly":true,"scope":"forms"}""", "rootsOnly")]
    [InlineData("""{"page":1,"pageSize":10,"scope":"catalogs"}""", "scope")]
    public async Task A_filter_the_caller_cannot_use_comes_back_as_the_argument_to_change(string arguments, string argument)
    {
        var forbidden = Error.Forbidden("Http.Forbidden", "Not allowed.");
        var source = Folders(new()
        {
            [nameof(IFormFolderQueryService.ListOptionsAsync)] = _ => Task.FromResult(Result.Failure<PagedResult<FormFolderOptionRow>>(forbidden)),
        });

        var result = await source.ExecuteAsync(Read(source, FormFolderReadSource.ListFolders), Arguments(arguments), Ct);

        var (field, reasons) = Assert.Single(Assert.IsType<ValidationError>(result.Error).Errors);
        Assert.Equal((argument, forbidden.Code), (field, Assert.Single(reasons)));
    }

    [Fact]
    public async Task The_assistant_reads_a_full_panel_by_pages_with_its_total_and_mcp_receives_it_whole()
    {
        var subfolders = Enumerable.Range(1, 10).Select(folder => new FormFolderPanelSubfolderItem(Guid.NewGuid(), $"Subcarpeta {folder}", "📁", null, 1,
            [.. Enumerable.Range(1, 50).Select(form => new FormFolderMenuFormItem(Guid.NewGuid(), $"Formulario {folder}-{form}", FormFolderOpenTarget.Entry, true))],
            60, true)).ToArray();
        var panel = new FormFolderPanelResponse(Guid.NewGuid(), "Operaciones", "📁", null, 1, false, null, [], 0, false, subfolders);
        var source = Folders(new() { [nameof(IFormFolderQueryService.GetPanelAsync)] = _ => Task.FromResult(Result.Success(panel)) });

        var read = await source.ExecuteAsync(Read(source, FormFolderReadSource.Menu), Arguments($$"""{"folderId":"{{panel.Id:D}}","page":2,"pageSize":20}"""), Ct);

        Assert.Same(panel, Assert.IsType<CapabilityValue<FormFolderPanelResponse>>(read.Value).Value);
        var shown = JsonSerializer.SerializeToElement(read.Value.AssistantProjection!.Data);
        Assert.Equal(600, shown.GetProperty("TotalFormCount").GetInt32());
        Assert.Equal(500, shown.GetProperty("Forms").GetProperty("TotalCount").GetInt32());
        var forms = shown.GetProperty("Forms").GetProperty("Items").EnumerateArray().ToArray();
        Assert.Equal(20, forms.Length);
        Assert.Equal(("Formulario 1-21", "Subcarpeta 1"), (forms[0].GetProperty("Name").GetString()!, forms[0].GetProperty("Subfolder").GetString()!));
        Assert.Equal(10, shown.GetProperty("Subfolders").GetProperty("TotalCount").GetInt32());
    }

    [Fact]
    public async Task The_assistant_reads_a_long_menu_by_pages_with_its_total()
    {
        var menu = new FormFolderMenuResponse(true,
            [.. Enumerable.Range(1, 30).Select(folder => new FormFolderMenuRootItem(Guid.NewGuid(), $"Carpeta {folder}", "📁", null, 1))]);
        var source = Folders(new() { [nameof(IFormFolderQueryService.GetMenuAsync)] = _ => Task.FromResult(Result.Success(menu)) });

        var read = await source.ExecuteAsync(Read(source, FormFolderReadSource.Menu), Arguments("{}"), Ct);

        var folders = JsonSerializer.SerializeToElement(read.Value.AssistantProjection!.Data).GetProperty("Folders");
        Assert.Equal((CapabilityLimits.PageRows, 30), (folders.GetProperty("Items").GetArrayLength(), folders.GetProperty("TotalCount").GetInt32()));
    }

    [Fact]
    public async Task A_search_in_the_menu_asks_only_for_the_places_of_the_matching_forms()
    {
        var root = Guid.NewGuid();
        SearchFormFolderMenuFormsRequest? asked = null;
        var place = new FormFolderFormPlace(Guid.NewGuid(), "Remito", Guid.NewGuid(), "Despacho", root, "Operaciones", FormFolderOpenTarget.Entry, true);
        var source = Folders(new()
        {
            [nameof(IFormFolderQueryService.SearchMenuFormsAsync)] = arguments =>
            {
                asked = (SearchFormFolderMenuFormsRequest)arguments[0]!;
                return Task.FromResult(Result.Success(PagedResult.Slice(new[] { place }, asked)));
            },
        });

        var read = await source.ExecuteAsync(Read(source, FormFolderReadSource.Menu), Arguments($$"""{"search":"Remito","folderId":"{{root:D}}"}"""), Ct);

        Assert.True(read.IsSuccess);
        var request = Assert.IsType<SearchFormFolderMenuFormsRequest>(asked);
        Assert.Equal(("Remito", root, 1, CapabilityLimits.PageRows), (request.Search!, request.FolderId!.Value, request.Page, request.PageSize));
    }

    [Fact]
    public async Task Listings_keep_every_field_of_the_screen_with_all_the_folders_and_the_version_that_assigning_asks_for()
    {
        var catalog = new FormCatalogRow(Guid.NewGuid(), "Sucursales", null, FormCatalogSource.Manual, FormCatalogValueType.Text, 4, true, true, null, 1);
        var form = new FormSummaryResponse(Guid.NewGuid(), "Pedido", "PED", FormAudience.Employees, FormStatus.Draft, 1,
            new DateTime(2026, 12, 25, 12, 0, 0, DateTimeKind.Utc), null, null, null, null, null, null, false, null, null);
        var catalogs = InterfaceStub.Of<IFormCatalogService>(new()
        {
            [nameof(IFormCatalogService.ListAsync)] = arguments =>
                Task.FromResult(Result.Success(PagedResult.Slice(new[] { catalog }, (ListFormCatalogsRequest)arguments[0]!))),
        });
        var definitions = InterfaceStub.Of<IFormDefinitionService>(new()
        {
            [nameof(IFormDefinitionService.ListAsync)] = arguments =>
                Task.FromResult(Result.Success(PagedResult.Slice(new[] { form }, (ListFormsRequest)arguments[0]!))),
        });
        var versions = InterfaceStub.Of<IFormFolderReader>(new()
        {
            [nameof(IFormFolderReader.ListCatalogFolderVersionsAsync)] = arguments => Versions(arguments, 7),
            [nameof(IFormFolderReader.ListFormFolderVersionsAsync)] = arguments => Versions(arguments, 9),
            [nameof(IFormFolderReader.ListCatalogBadgesAsync)] = Placed,
            [nameof(IFormFolderReader.ListFormBadgesAsync)] = Placed,
        });

        await AssertRowAsync<FormCatalogRow>(new FormFolderReadSource(null!, catalogs, versions), FormFolderReadSource.ListCatalogs, 7);
        await AssertRowAsync<FormSummaryResponse>(new FormReadSource(definitions, versions), "org_forms", 9);

        static Task<IReadOnlyDictionary<Guid, uint>> Versions(object?[] arguments, uint version) => Task.FromResult<IReadOnlyDictionary<Guid, uint>>(
            ((IReadOnlyCollection<Guid>)arguments[0]!).ToDictionary(id => id, _ => version));

        // Está en cinco: la fila de la pantalla muestra tres, y quien lee por el Asistente o por MCP las necesita todas.
        static Task<IReadOnlyDictionary<Guid, FormFolderBadgesRow>> Placed(object?[] arguments)
        {
            Assert.Equal(FormFolderLimits.MaxReadFolders, arguments[1]);
            FormFolderBadge[] five = [.. Enumerable.Range(1, 5).Select(number => new FormFolderBadge(Guid.NewGuid(), $"Carpeta {number}", "📁"))];
            return Task.FromResult<IReadOnlyDictionary<Guid, FormFolderBadgesRow>>(
                ((IReadOnlyCollection<Guid>)arguments[0]!).ToDictionary(id => id, _ => new FormFolderBadgesRow(five, five.Length)));
        }
    }

    // Las filas se arman a mano: un campo que se sume a la pantalla no puede faltar en silencio para quien lee por MCP.
    private static async Task AssertRowAsync<T>(IReadCapabilitySource source, string key, uint version)
    {
        var read = await source.ExecuteAsync(Read(source, key), Arguments("""{"page":1,"pageSize":10}"""), Ct);

        var row = Assert.Single(JsonSerializer.SerializeToElement<object>(read.Value).GetProperty("Value").GetProperty("Items").EnumerateArray());
        Assert.Equal(typeof(T).GetProperties(BindingFlags.Public | BindingFlags.Instance).Select(property => property.Name)
                .Append("FoldersVersion").Order(StringComparer.Ordinal),
            row.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal));
        Assert.Equal(version, row.GetProperty("FoldersVersion").GetUInt32());
        Assert.Equal(5, row.GetProperty("Folders").GetArrayLength());
    }

    private static FormFolderReadSource Folders(Dictionary<string, Func<object?[], object?>> queries) =>
        new(InterfaceStub.Of<IFormFolderQueryService>(queries), null!, null!);

    private static ReadCapability Read(IReadCapabilitySource source, string key) => source.Capabilities.Single(capability => capability.Key == key);

    private static CapabilityArguments Arguments(string json) => new(JsonSerializer.Deserialize<JsonElement>(json));
}

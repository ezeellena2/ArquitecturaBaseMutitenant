using System.Resources;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Resources;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// Lecturas del catálogo de capacidades para carpetas (selector, detalle administrativo, menú/panel) y listado de catálogos
/// filtrable por carpeta o sin carpeta (E26, B6).
/// </summary>
internal sealed class FormFolderReadSource(IFormFolderQueryService folders, IFormCatalogService catalogs, IFormFolderReader reader)
    : IReadCapabilitySource
{
    internal const string ListFolders = "org_form_folders";
    internal const string GetFolder = "org_form_folder";
    internal const string Menu = "org_form_folder_menu";
    internal const string ListCatalogs = "org_form_catalogs";

    private const string ScopeParameter = "scope";
    private const string RootsOnlyParameter = "rootsOnly";

    public ResourceManager Texts => FormsTexts.ResourceManager;

    public IReadOnlyList<ReadCapability> Capabilities { get; } =
    [
        new(ListFolders, 1, Access.Business, [], "forms",
            [
                CapabilityParameter.Page,
                CapabilityParameter.PageSize,
                new("search", "string"),
                new(ScopeParameter, "string", Values: ["forms", "catalogs"]),
                new(RootsOnlyParameter, "boolean"),
            ],
            AnyOfPermissions: FormFolderAccessPolicy.OptionPermissions)
        {
            Exposure = CapabilityExposure.Organization,
            Routes = ["GET api/organization/forms/folders/options"],
            Screen = "business.forms",
        },
        new(GetFolder, 1, Access.Business, [Permissions.Forms.Manage], "forms", [new("folderId", "uuid", true)])
        {
            Exposure = CapabilityExposure.Organization,
            Routes = ["GET api/organization/forms/folders/{id}"],
            Screen = "business.forms.folders",
        },
        new(Menu, 1, Access.Business, [], "forms",
            [
                new("search", "string"),
                new("folderId", "uuid"),
                CapabilityParameter.Page with { Required = false },
                CapabilityParameter.PageSize with { Required = false },
            ],
            AnyOfPermissions: FormFolderAccessPolicy.MenuPermissions)
        {
            Exposure = CapabilityExposure.Organization,
            Routes = ["GET api/organization/forms/folders/menu", "GET api/organization/forms/folders/{id}/panel"],
            Screen = "business.forms.folders",
        },
        new(ListCatalogs, 1, Access.Business, [Permissions.Forms.CatalogsRead], "forms",
            [
                CapabilityParameter.Page,
                CapabilityParameter.PageSize,
                new("search", "string"),
                new("source", "string", Values: Enum.GetNames<FormCatalogSourceFilter>()),
                new("status", "string", Values: Enum.GetNames<FormCatalogStatusFilter>()),
                new("folderId", "uuid"),
                new("withoutFolder", "boolean"),
            ])
        {
            Exposure = CapabilityExposure.Organization,
            Routes = ["GET api/organization/forms/catalogs"],
            Screen = "business.forms.catalogs",
        },
    ];

    public async Task<Result<CapabilityData>> ExecuteAsync(ReadCapability capability, CapabilityArguments arguments, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(capability);
        ArgumentNullException.ThrowIfNull(arguments);
        return capability.Key switch
        {
            ListFolders => await ExecuteListFoldersAsync(arguments, ct),
            GetFolder => await ExecuteGetFolderAsync(arguments, ct),
            Menu => await ExecuteMenuAsync(arguments, ct),
            ListCatalogs => await ExecuteListCatalogsAsync(arguments, ct),
            _ => throw new ArgumentOutOfRangeException(nameof(capability), capability.Key, "Not a form folder capability."),
        };
    }

    private async Task<Result<CapabilityData>> ExecuteListFoldersAsync(CapabilityArguments arguments, CancellationToken ct)
    {
        var rootsOnly = arguments.Flag(RootsOnlyParameter) ?? false;
        var page = await folders.ListOptionsAsync(new ListFormFolderOptionsRequest
        {
            Page = arguments.Page,
            PageSize = arguments.PageSize,
            Search = arguments.Text("search"),
            Scope = arguments.Text(ScopeParameter),
            RootsOnly = rootsOnly,
        }, ct);
        if (page.IsSuccess) return CapabilityValue.Of(page.Value, new(new
        {
            Items = page.Value.Items.Take(CapabilityLimits.PageRows).ToArray(),
            page.Value.TotalCount,
            page.Value.HasNext,
            Partial = false,
        }, []));

        // Quien llega hasta acá puede usar la lectura; lo que no puede es ese filtro. Vuelve como un argumento para corregir, porque
        // un «sin permiso» corta la respuesta del Asistente.
        return page.Error.Type == ErrorType.Forbidden
            ? new ValidationError(new Dictionary<string, string[]>(StringComparer.Ordinal)
            {
                [rootsOnly ? RootsOnlyParameter : ScopeParameter] = [page.Error.Code],
            })
            : page.Error;
    }

    private async Task<Result<CapabilityData>> ExecuteGetFolderAsync(CapabilityArguments arguments, CancellationToken ct)
    {
        var detail = await folders.GetDetailAsync(arguments.Id("folderId")!.Value, ct);
        return detail.IsFailure ? detail.Error : CapabilityValue.Of(detail.Value, new(new
        {
            Folder = detail.Value,
            Partial = false,
        }, []));
    }

    // Con búsqueda contesta «¿dónde abro Remito?» con una fila por carpeta. Sin búsqueda da el menú o el panel de la pantalla, que
    // enteros no entran en un turno: al modelo le llega una página de cada lista, con su total.
    private async Task<Result<CapabilityData>> ExecuteMenuAsync(CapabilityArguments arguments, CancellationToken ct)
    {
        if (arguments.Text("search") is { Length: > 0 } search)
        {
            var found = await folders.SearchMenuFormsAsync(new SearchFormFolderMenuFormsRequest
            {
                Page = arguments.Page,
                PageSize = arguments.PageSize,
                Search = search,
                FolderId = arguments.Id("folderId"),
            }, ct);
            return found.IsFailure ? found.Error : CapabilityValue.Of(found.Value, new(new
            {
                Items = found.Value.Items.Take(CapabilityLimits.PageRows).ToArray(),
                found.Value.TotalCount,
                found.Value.HasNext,
                Partial = false,
            }, []));
        }

        if (arguments.Id("folderId") is { } folderId)
        {
            var panel = await PanelOfFolderOrSubfolderAsync(folderId, ct);
            return panel.IsFailure ? panel.Error : CapabilityValue.Of(panel.Value, new(PanelPage(panel.Value, arguments), []));
        }

        var menu = await folders.GetMenuAsync(ct);
        return menu.IsFailure ? menu.Error : CapabilityValue.Of(menu.Value, new(new
        {
            menu.Value.CanManageFolders,
            Folders = PagedResult.Slice(menu.Value.Folders, arguments.Page, arguments.PageSize)
                .Map(folder => new { folder.Id, folder.Name, folder.Icon }),
            Partial = false,
        }, []));
    }

    // La ruta del panel solo abre carpetas principales. Una subcarpeta sale de la de su principal, así nadie ve de ella más que ahí.
    private async Task<Result<FormFolderPanelResponse>> PanelOfFolderOrSubfolderAsync(Guid folderId, CancellationToken ct)
    {
        var panel = await folders.GetPanelAsync(folderId, ct);
        if (panel.IsSuccess || panel.Error.Code != FormFolderErrors.NotFoundCode) return panel;

        var all = await reader.ListAllMetaAsync(ct);
        if (all.SingleOrDefault(folder => folder.Id == folderId)?.ParentFolderId is not { } parentId) return panel;

        var parent = await folders.GetPanelAsync(parentId, ct);
        if (parent.IsFailure) return parent.Error;

        return parent.Value.Subfolders.SingleOrDefault(folder => folder.Id == folderId) is { } sub
            ? new FormFolderPanelResponse(sub.Id, sub.Name, sub.Icon, sub.SystemKey, sub.Version, parent.Value.CanManage,
                CatalogCount: null, sub.Forms, sub.TotalFormCount, sub.HasMoreForms, [])
            : panel.Error;
    }

    private static object PanelPage(FormFolderPanelResponse panel, CapabilityArguments arguments)
    {
        object[] forms =
        [
            .. panel.Forms.Select(form => Row(form, null)),
            .. panel.Subfolders.SelectMany(folder => folder.Forms.Select(form => Row(form, folder.Name))),
        ];
        return new
        {
            panel.Id,
            panel.Name,
            panel.Icon,
            panel.CanManage,
            panel.CatalogCount,
            // El panel puede traer menos formularios de los que hay: el total es el de la carpeta con sus subcarpetas.
            TotalFormCount = panel.TotalFormCount + panel.Subfolders.Sum(folder => folder.TotalFormCount),
            Forms = PagedResult.Slice(forms, arguments.Page, arguments.PageSize),
            Subfolders = PagedResult.Slice(panel.Subfolders, arguments.Page, arguments.PageSize)
                .Map(folder => new { folder.Id, folder.Name, folder.Icon, folder.TotalFormCount }),
            Partial = false,
        };

        static object Row(FormFolderMenuFormItem form, string? subfolder) =>
            new { form.Id, form.Name, form.OpenTarget, form.CanAddRecord, Subfolder = subfolder };
    }

    private async Task<Result<CapabilityData>> ExecuteListCatalogsAsync(CapabilityArguments arguments, CancellationToken ct)
    {
        var list = await catalogs.ListAsync(new ListFormCatalogsRequest
        {
            Page = arguments.Page,
            PageSize = arguments.PageSize,
            Search = arguments.Text("search"),
            Source = arguments.EnumValue<FormCatalogSourceFilter>("source"),
            Status = arguments.EnumValue<FormCatalogStatusFilter>("status"),
            FolderId = arguments.Id("folderId"),
            WithoutFolder = arguments.Flag("withoutFolder") ?? false,
        }, ct);
        if (list.IsFailure) return list.Error;

        Guid[] ids = [.. list.Value.Items.Select(row => row.Id)];
        var versions = await reader.ListCatalogFolderVersionsAsync(ids, ct);
        var placed = await reader.ListCatalogBadgesAsync(ids, FormFolderLimits.MaxReadFolders, ct);
        return CapabilityValue.Of(list.Value.Map(row => new
        {
            row.Id,
            row.Name,
            row.Description,
            row.Source,
            row.ValueType,
            row.OptionsCount,
            row.IsActive,
            row.Usable,
            row.UnusableReason,
            row.UsedByCount,
            row.IsProposal,
            Folders = placed.GetValueOrDefault(row.Id)?.Badges ?? [],
            row.FolderCount,
            FoldersVersion = versions[row.Id],
        }), new(new
        {
            Items = list.Value.Items.Take(CapabilityLimits.PageRows).ToArray(),
            list.Value.TotalCount,
            list.Value.HasNext,
            Partial = false,
        }, []));
    }
}

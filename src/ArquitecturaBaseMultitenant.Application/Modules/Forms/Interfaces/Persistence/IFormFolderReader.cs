using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;

/// <summary>
/// Una carpeta sin lo que tiene adentro. Como mucho son 500 por organización, así que se leen juntas para armar el árbol.
/// </summary>
public sealed record FormFolderMetaRow(Guid Id, Guid? ParentFolderId, string Name, string Icon, string? SystemKey, uint Version);

/// <summary>Un formulario visible en una carpeta, con lo que hace falta para decidir qué abre.</summary>
public sealed record FormFolderMenuFormRow(Guid FolderId, Guid FormId, string Name, FormAudience Audience, bool HasPendingApproval);

/// <summary>Un formulario encontrado y una de sus carpetas: sale una fila por cada lugar donde está.</summary>
public sealed record FormFolderPlacedFormRow(Guid FormId, string Name, FormAudience Audience, bool HasPendingApproval,
    Guid FolderId, string FolderName, Guid? ParentFolderId, string? ParentFolderName);

/// <summary>Cuánto hay en una carpeta, sola y con sus subcarpetas. Lo que está en dos se cuenta una vez.</summary>
public sealed record FormFolderCountsRow(int SubfolderCount, int FormCount, int CatalogCount, int DirectFormCount, int DirectCatalogCount);

/// <summary>Las primeras carpetas de una fila y cuántas son en total, para mostrar «+N» sin leerlas todas.</summary>
public sealed record FormFolderBadgesRow(IReadOnlyList<FormFolderBadge> Badges, int TotalCount);

/// <summary>
/// Qué puede hacer quien pide. <c>MemberUserId</c> y <c>ApprovalViewer</c> son de una persona: con una credencial de integración van en
/// null y no suman respuestas propias ni aprobaciones.
/// </summary>
public sealed record FormFolderMenuVisibility(
    bool CanManageFolders,
    bool CanReadForms,
    bool CanReadRecords,
    bool CanCreateRecords,
    bool CanDecideApprovals,
    FormApprovalViewer? ApprovalViewer,
    Guid? MemberUserId = null);

/// <summary>Qué carpetas ofrece un selector: a quien usa solo una parte no se le nombran las demás.</summary>
public enum FormFolderOptionVisibilityMode
{
    All,
    WithCatalogsOnly,
    WithVisibleFormsOnly,
}

/// <summary>Con qué permisos se arma la lista de un selector. La decide el servicio y la consulta solo la aplica.</summary>
public sealed record FormFolderOptionVisibility(
    FormFolderOptionVisibilityMode Mode,
    FormFolderMenuVisibility? FormVisibility = null,
    bool IncludeCatalogFolders = false);

/// <summary>Proyecciones de solo lectura para menú, panel, selector y badges de carpetas (E26).</summary>
public interface IFormFolderReader
{
    Task<bool> ExistsAsync(Guid folderId, CancellationToken ct);
    Task<IReadOnlyList<FormFolderMetaRow>> ListAllMetaAsync(CancellationToken ct);

    /// <summary>Las carpetas con algún formulario visible para esa persona: una fila por carpeta, nunca por formulario.</summary>
    Task<IReadOnlyList<Guid>> ListFolderIdsWithVisibleFormsAsync(FormFolderMenuVisibility visibility, CancellationToken ct);

    /// <summary>Cuántos formularios visibles tiene cada carpeta pedida; la que no tiene ninguno no viene.</summary>
    Task<IReadOnlyDictionary<Guid, int>> ListVisibleFormCountsAsync(FormFolderMenuVisibility visibility, IReadOnlyCollection<Guid> folderIds, CancellationToken ct);

    /// <summary>Los primeros <paramref name="perFolder"/> formularios visibles de cada carpeta, por nombre, cortados en la base.</summary>
    Task<IReadOnlyList<FormFolderMenuFormRow>> ListVisibleMenuFormsAsync(FormFolderMenuVisibility visibility, IReadOnlyCollection<Guid> folderIds, int perFolder, CancellationToken ct);

    /// <summary>Busca por nombre los formularios visibles y dice en qué carpetas está cada uno.</summary>
    Task<PagedResult<FormFolderPlacedFormRow>> SearchVisibleMenuFormsAsync(SearchFormFolderMenuFormsRequest request, FormFolderMenuVisibility visibility, CancellationToken ct);

    Task<int> CountCatalogsInFoldersAsync(IReadOnlyCollection<Guid> folderIds, CancellationToken ct);
    Task<FormFolderCountsRow?> FindDetailCountsAsync(Guid folderId, CancellationToken ct);
    Task<PagedResult<FormFolderOptionRow>> ListOptionsAsync(ListFormFolderOptionsRequest request, FormFolderOptionVisibility visibility, CancellationToken ct);
    Task<PagedResult<FormFolderFormOptionRow>> ListAssignableFormsAsync(ListFormFolderFormsRequest request, CancellationToken ct);

    /// <summary>Las primeras <paramref name="perElement"/> carpetas de cada formulario y cuántas tiene; el que no tiene ninguna no viene.</summary>
    Task<IReadOnlyDictionary<Guid, FormFolderBadgesRow>> ListFormBadgesAsync(IReadOnlyCollection<Guid> formIds, int perElement, CancellationToken ct);
    Task<IReadOnlyDictionary<Guid, FormFolderBadgesRow>> ListCatalogBadgesAsync(IReadOnlyCollection<Guid> catalogIds, int perElement, CancellationToken ct);

    /// <summary>El número que piden las acciones de asignar carpetas (<see cref="FormFolderMembershipRevision.ToVersion"/>), calculado con
    /// todas las carpetas de cada elemento y no con las que muestra la fila. Uno sin carpetas también viene.</summary>
    Task<IReadOnlyDictionary<Guid, uint>> ListFormFolderVersionsAsync(IReadOnlyCollection<Guid> formIds, CancellationToken ct);
    Task<IReadOnlyDictionary<Guid, uint>> ListCatalogFolderVersionsAsync(IReadOnlyCollection<Guid> catalogIds, CancellationToken ct);

    Task<IReadOnlyList<Guid>?> ListFolderIdsForFormAsync(Guid formId, CancellationToken ct);
    Task<IReadOnlyList<Guid>?> ListFolderIdsForCatalogAsync(Guid catalogId, CancellationToken ct);
    Task<FormFolderMetaRow?> FindBySystemKeyAsync(string systemKey, CancellationToken ct);
}

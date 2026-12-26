using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;

/// <summary>
/// Escritura y bloqueos ordenados de carpetas y sus vínculos dentro de la UoW (E26). Todo el que escribe toma la organización: entera
/// para cambiar el árbol y compartida, adentro de <see cref="LockFoldersAsync"/>, para cambiar lo que hay en una carpeta.
/// </summary>
public interface IFormFolderRepository
{
    /// <summary>Hasta el commit nadie más escribe carpetas ni vínculos en la organización: lo que se lee después no cambia.</summary>
    Task LockOrganizationAsync(CancellationToken ct);

    /// <summary>
    /// Bloquea juntas, ordenadas por Id, las carpetas pedidas y la que contiene a cada una, y las devuelve como quedaron al
    /// bloquearlas. La que no existe no viene.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, FormFolder>> LockFoldersAsync(IReadOnlyCollection<Guid> folderIds, CancellationToken ct);
    Task<IReadOnlyList<Guid>> LockExistingFormIdsAsync(IReadOnlyCollection<Guid> formIds, CancellationToken ct);
    Task<bool> LockCatalogForShareAsync(Guid catalogId, CancellationToken ct);

    Task<int> CountAsync(CancellationToken ct);
    Task<FormFolder?> FindBySystemKeyAsync(string systemKey, CancellationToken ct);
    Task<FormFolder?> FindRootByNormalizedNameAsync(string normalizedName, CancellationToken ct);
    Task<bool> ExistsNameInParentAsync(Guid? parentFolderId, string normalizedName, Guid? excludeFolderId, CancellationToken ct);
    Task<IReadOnlyList<Guid>> ListSubfolderIdsAsync(Guid parentFolderId, CancellationToken ct);
    Task<bool> HasSubfoldersAsync(Guid folderId, CancellationToken ct);

    Task<IReadOnlyList<Guid>> ListFolderIdsForFormAsync(Guid formId, CancellationToken ct);
    Task<IReadOnlyList<FormFolderForm>> ListFormLinksInFolderAsync(Guid folderId, IReadOnlyCollection<Guid> formIds, CancellationToken ct);
    Task<IReadOnlyList<FormFolderForm>> ListFormLinksForFormAsync(Guid formId, CancellationToken ct);
    Task<IReadOnlyList<Guid>> ListFolderIdsForCatalogAsync(Guid catalogId, CancellationToken ct);
    Task<IReadOnlyList<FormFolderCatalog>> ListCatalogLinksForCatalogAsync(Guid catalogId, CancellationToken ct);

    void Add(FormFolder folder);

    /// <summary>Avanza la versión aunque no cambie ningún dato propio, como cuando cambia lo que la carpeta tiene adentro.</summary>
    void MarkUpdated(FormFolder folder);
    void Remove(FormFolder folder);
    void AddFormLink(FormFolderForm link);
    void RemoveFormLinks(IEnumerable<FormFolderForm> links);
    void AddCatalogLink(FormFolderCatalog link);
    void RemoveCatalogLinks(IEnumerable<FormFolderCatalog> links);
}

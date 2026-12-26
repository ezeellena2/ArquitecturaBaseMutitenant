using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

/// <summary>
/// Vínculo de pertenencia organizativa entre una carpeta y un catálogo de la misma organización (E26). No constituye evidencia
/// histórica de uso de la decisión 320.
/// </summary>
public sealed class FormFolderCatalog : ITenantOwned
{
    private FormFolderCatalog() { }

    public Guid TenantId { get; private set; }
    public Guid FolderId { get; private set; }
    public Guid CatalogId { get; private set; }
    public DateTime AssignedAtUtc { get; private set; }
    public Guid? AssignedBy { get; private set; }

    public static FormFolderCatalog Create(Guid folderId, Guid catalogId, DateTime assignedAtUtc, Guid? assignedBy)
    {
        if (folderId == Guid.Empty || catalogId == Guid.Empty)
            throw new ArgumentException("Folder and catalog identifiers are required.");
        return new FormFolderCatalog
        {
            FolderId = folderId,
            CatalogId = catalogId,
            AssignedAtUtc = StoredInstant.Truncate(assignedAtUtc),
            AssignedBy = assignedBy,
        };
    }
}

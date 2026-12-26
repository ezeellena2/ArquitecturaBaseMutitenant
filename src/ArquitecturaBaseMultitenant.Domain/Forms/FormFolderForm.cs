using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

/// <summary>Vínculo de pertenencia organizativa entre una carpeta y un formulario de la misma organización (E26).</summary>
public sealed class FormFolderForm : ITenantOwned
{
    private FormFolderForm() { }

    public Guid TenantId { get; private set; }
    public Guid FolderId { get; private set; }
    public Guid FormId { get; private set; }
    public DateTime AssignedAtUtc { get; private set; }
    public Guid? AssignedBy { get; private set; }

    public static FormFolderForm Create(Guid folderId, Guid formId, DateTime assignedAtUtc, Guid? assignedBy)
    {
        if (folderId == Guid.Empty || formId == Guid.Empty)
            throw new ArgumentException("Folder and form identifiers are required.");
        return new FormFolderForm
        {
            FolderId = folderId,
            FormId = formId,
            AssignedAtUtc = StoredInstant.Truncate(assignedAtUtc),
            AssignedBy = assignedBy,
        };
    }
}

using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// Deja en la auditoría lo que entró y salió de las carpetas, con una sola entrada por hecho. Los datos van adentro de una clave única,
/// que <c>OrganizationAuditEntryBuilder</c> toma como variante del resumen: así se lee «Cambió las carpetas de un formulario» y no
/// «Editó un formulario».
/// </summary>
internal static class FormFolderAuditWriter
{
    internal const string FoldersAssignedKey = "FoldersAssigned";
    internal const string FormsAssignedKey = "FormsAssigned";

    /// <summary>Las carpetas de un formulario o de un catálogo.</summary>
    internal static void RecordFolders(this IAuditLog auditLog, string entityType, Guid entityId, Guid[] addedIds, Guid[] removedIds) =>
        Record(auditLog, entityType, entityId, FoldersAssignedKey, new
        {
            addedCount = addedIds.Length,
            removedCount = removedIds.Length,
            addedFolderIds = addedIds,
            removedFolderIds = removedIds,
        });

    /// <summary>Los formularios de una carpeta.</summary>
    internal static void RecordForms(this IAuditLog auditLog, Guid folderId, Guid[] addedIds, Guid[] removedIds) =>
        Record(auditLog, nameof(FormFolder), folderId, FormsAssignedKey, new
        {
            addedCount = addedIds.Length,
            removedCount = removedIds.Length,
            addedFormIds = addedIds,
            removedFormIds = removedIds,
        });

    private static void Record(IAuditLog auditLog, string entityType, Guid entityId, string key, object data) =>
        auditLog.Record(AuditAction.Updated, entityType, entityId,
            new Dictionary<string, object?>(StringComparer.Ordinal) { [key] = data });
}

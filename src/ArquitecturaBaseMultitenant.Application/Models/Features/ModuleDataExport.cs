namespace ArquitecturaBaseMultitenant.Application.Models.Features;

/// <summary>El solicitante y su período se resuelven en el servidor. Un reemplazo listo cambia el identificador del archivo.</summary>
internal sealed record ModuleDataExport(ModuleDataCycle Cycle, Guid ExportId, Guid UserId, Guid PeriodId, Guid StoredFileId);

/// <summary>Lectura vigente al abrir y al entregar. El lector devuelve ausencia ante cuenta, organización o membresía inactiva.</summary>
internal sealed record ModuleDataExportAccess(ModuleDataExport Current, Guid UserId, Guid PeriodId,
    IReadOnlySet<string> Permissions, bool Retained, bool HasFullScope);

/// <summary>Una unidad y sus dependencias se evalúan juntas. Si faltó comprobar una referencia se conserva la unidad.</summary>
internal sealed record ModuleDataReferences(bool Fiscal, bool Mandatory, bool InUse, bool Complete)
{
    internal bool CanRelease => Complete && !Fiscal && !Mandatory && !InUse;
}

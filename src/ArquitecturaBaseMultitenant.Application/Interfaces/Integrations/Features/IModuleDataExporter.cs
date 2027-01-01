using ArquitecturaBaseMultitenant.Application.Models.Features;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;

/// <summary>El aporte del módulo declara el permiso y el alcance que necesita su archivo.</summary>
internal interface IModuleDataExporter
{
    string Key { get; }
    bool CanExport(ModuleDataExportAccess access);
}

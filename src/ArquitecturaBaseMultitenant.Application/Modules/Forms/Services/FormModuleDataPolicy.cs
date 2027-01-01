using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Models.Features;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>La unidad de guarda es la respuesta con su historial, archivos y aprobaciones, independientemente del canal.</summary>
internal sealed class FormModuleDataPolicy : IModuleDataExporter
{
    private const string Module = "forms";
    public string Key => Module;

    public bool CanExport(ModuleDataExportAccess access) =>
        access.Permissions.Contains(Permissions.Forms.RecordsRead)
        && access.Permissions.Contains(Permissions.Forms.RecordsExport);

    internal static FormModuleDataGroup? Select(ModuleDataCycle cycle, FormModuleDataGroup group)
    {
        if (!cycle.IsValid || cycle.Key != Module || cycle.TenantId != group.TenantId || group.RecordId == Guid.Empty
            || !FormRecord.Channels.Contains(group.Channel) || !group.References.Complete
            || group.FileIds.Contains(Guid.Empty) || group.HistoryIds.Contains(Guid.Empty)
            || group.ApprovalIds.Contains(Guid.Empty)) return null;
        return group.Respondent switch
        {
            FormRespondentKind.Member when group.ContactId is null => group,
            FormRespondentKind.Contact when group.ContactId is { } id && id != Guid.Empty => group,
            _ => null,
        };
    }

    internal static bool CanPurge(ModuleDataCycle cycle, FormModuleDataGroup group) =>
        Select(cycle, group) is not null && group.References.CanRelease;
}

/// <summary>Referencias de una respuesta en el espacio de la organización. La ficha de cliente no forma parte del grupo.</summary>
internal sealed record FormModuleDataGroup(Guid TenantId, Guid RecordId, string Channel, FormRespondentKind Respondent,
    Guid? ContactId, IReadOnlyList<Guid> FileIds, IReadOnlyList<Guid> HistoryIds, IReadOnlyList<Guid> ApprovalIds,
    ModuleDataReferences References);

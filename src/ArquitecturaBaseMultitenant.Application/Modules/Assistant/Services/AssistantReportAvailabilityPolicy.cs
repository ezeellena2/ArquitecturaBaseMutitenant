using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Services.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Assistant;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>
/// Si un reporte guardado se puede volver a mostrar o descargar ahora, y por qué no (ADR 0074, pilar 2). Decide sin escribir: el
/// motivo es para la tarjeta; la autorización al ejecutar la hace siempre <see cref="CapabilityInvoker"/>.
/// </summary>
internal sealed class AssistantReportAvailabilityPolicy(ReportQueryPolicy datasets, ICapabilityCaller caller, AssistantSnapshotPrivacyGuard privacy)
{
    /// <summary>
    /// Antes de correr: el dataset con esa versión ya no está, el módulo está apagado, quien pide ya no tiene su acceso o sus
    /// permisos, o una persona que proyectó al guardarse (o quien pide) se dio de baja.
    /// </summary>
    internal async Task<(ReportDatasetDefinition? Definition, AssistantReportUnavailableReason? Reason)> CheckAsync(AssistantReportBase report,
        CancellationToken ct)
    {
        if (datasets.Find(report.Dataset, report.DatasetVersion) is not { } definition) return (null, AssistantReportUnavailableReason.Dataset);
        if (caller.Access != definition.Access) return (definition, AssistantReportUnavailableReason.Permission);
        if (!await caller.CanInvokeAsync(definition.Access, [], definition.Module, null, ct)) return (definition, AssistantReportUnavailableReason.Module);
        if (!await caller.CanInvokeAsync(definition.Access, definition.Permissions, definition.Module, null, ct))
            return (definition, AssistantReportUnavailableReason.Permission);
        if ((await privacy.CheckAsync(report.OwnerUserId, report.SubjectUserIds, ct)).IsFailure)
            return (definition, AssistantReportUnavailableReason.Subject);
        return (definition, null);
    }

    /// <summary>Disponibilidad de la descarga para la tarjeta; la ejecución revalida este permiso antes y después.</summary>
    internal async Task<bool?> CanExportAsync(ReportDatasetDefinition definition, CancellationToken ct) =>
        definition.ExportPermission is null ? null : await caller.CanInvokeAsync(definition.Access,
            definition.ToCapability(export: true).Permissions, definition.Module, null, ct);

    /// <summary>
    /// Después de correr: la corrida de ahora puede proyectar personas que el turno no vio (más allá de sus filas, o que aparecieron
    /// después). Si alguna se dio de baja, el reporte deja de estar disponible igual que con las guardadas.
    /// </summary>
    internal async Task<bool> LostSubjectAsync(AssistantReportBase report, ReportResult result, CancellationToken ct)
    {
        var unseen = result.SubjectUserIds.Except(report.SubjectUserIds).ToArray();
        return unseen.Length > 0 && (await privacy.CheckAsync(report.OwnerUserId, unseen, ct)).IsFailure;
    }
}

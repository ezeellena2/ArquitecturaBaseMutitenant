using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>Restringe cada lectura a su origen y conserva la identidad del lector hasta la entrega.</summary>
internal sealed class HelpdeskFailureReadGuard(IHelpdeskFailureReader reader, HelpdeskAccessGuard access,
    PlatformHelpdeskAccessGuard platform)
{
    internal async Task<HelpdeskFailureSummary?> SummaryAsync(Guid requestId, bool all, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (!all || requestId == Guid.Empty) return null;
        var initial = await access.CheckReadAsync(true, false, ct);
        if (initial.IsFailure) return null;
        var row = await reader.FindSummaryAsync(initial.Value.TenantId, requestId, ct);
        if (row?.RequestId != requestId) return null;
        return await new HelpdeskFailureSummaryPolicy(access).ProjectAsync(initial.Value, all, row.Summary, ct);
    }

    internal async Task<HelpdeskFailureRow?> DiagnosisAsync(Guid id, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (id == Guid.Empty) return null;
        var initial = await platform.CheckAsync(ct);
        if (initial.IsFailure) return null;
        var row = await reader.FindIncidentAsync(id, ct);
        if (row?.Incident.Id != id || row.Incident.OrganizationId == Guid.Empty
            || row.Incident.OccurredAtUtc.Kind != DateTimeKind.Utc || row.Incident.Occurrences < 1) return null;
        var current = await platform.CheckAsync(ct);
        ct.ThrowIfCancellationRequested();
        return current.IsSuccess && current.Value == initial.Value ? row : null;
    }
}

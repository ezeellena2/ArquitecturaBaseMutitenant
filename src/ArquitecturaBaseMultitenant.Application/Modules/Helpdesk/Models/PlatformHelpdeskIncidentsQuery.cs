using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

/// <summary>Incidentes centrales en orden cronológico inverso, sin abrir la organización ni incluir el diagnóstico en la lista.</summary>
public sealed record PlatformHelpdeskIncidentsQuery : CursorRequest;

public sealed record PlatformHelpdeskIncidentResponse(Guid Id, Guid? OrganizationId, string? OrganizationName,
    string Reference, DateTime OccurredAtUtc, HelpdeskRequestStatus Status, long Occurrences)
{
    public override string ToString() => nameof(PlatformHelpdeskIncidentResponse);
}

public sealed record PlatformHelpdeskIncidentsResponse(IReadOnlyList<PlatformHelpdeskIncidentResponse> Items,
    string? NextCursor, bool HasMore)
{
    public override string ToString() => nameof(PlatformHelpdeskIncidentsResponse);
}

public sealed record PlatformHelpdeskIncidentDetailResponse(PlatformHelpdeskIncidentResponse Incident,
    HelpdeskFailureDiagnosis Diagnosis)
{
    public override string ToString() => nameof(PlatformHelpdeskIncidentDetailResponse);
}

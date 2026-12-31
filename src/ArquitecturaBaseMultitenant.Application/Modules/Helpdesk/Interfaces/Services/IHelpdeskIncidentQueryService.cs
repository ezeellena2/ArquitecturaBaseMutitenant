using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;

/// <summary>Entrega el resumen de la organización o las lecturas técnicas exclusivas de Plataforma.</summary>
public interface IHelpdeskIncidentQueryService
{
    Task<Result<HelpdeskFailureSummary>> SummaryAsync(Guid id, CancellationToken ct);
    Task<Result<PlatformHelpdeskIncidentsResponse>> ListAsync(PlatformHelpdeskIncidentsQuery query, CancellationToken ct);
    Task<Result<PlatformHelpdeskIncidentDetailResponse>> DiagnosisAsync(Guid id, CancellationToken ct);
}

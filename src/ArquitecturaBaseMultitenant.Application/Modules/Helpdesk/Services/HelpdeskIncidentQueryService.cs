using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>El detalle revalida su ámbito y la página técnica solo se entrega al mismo operador autorizado.</summary>
internal sealed class HelpdeskIncidentQueryService(HelpdeskFailureReadGuard details, PlatformHelpdeskAccessGuard access,
    IHelpdeskFailureReader reader, IRequestValidator validator, TimeProvider clock, ILogger<HelpdeskIncidentQueryService> logger)
    : IHelpdeskIncidentQueryService
{
    public Task<Result<HelpdeskFailureSummary>> SummaryAsync(Guid id, CancellationToken ct) =>
        OperationLog.RunAsync<HelpdeskFailureSummary>(logger, clock, "HelpdeskIncidentSummary", async () =>
        {
            var summary = await details.SummaryAsync(id, all: true, ct);
            return summary is null ? HelpdeskRequestErrors.NotFound : summary;
        });

    public Task<Result<PlatformHelpdeskIncidentsResponse>> ListAsync(PlatformHelpdeskIncidentsQuery query, CancellationToken ct) =>
        OperationLog.RunAsync<PlatformHelpdeskIncidentsResponse>(logger, clock, "HelpdeskIncidents", async () =>
        {
            ct.ThrowIfCancellationRequested();
            var actor = await access.CheckAsync(ct);
            if (actor.IsFailure) return actor.Error;
            if (await validator.ValidateAsync(query, ct) is { } invalid) return invalid;
            var page = await reader.ListAsync(query, ct);
            var current = await access.CheckAsync(ct);
            ct.ThrowIfCancellationRequested();
            if (current.IsFailure) return current.Error;
            return actor.Value == current.Value ? page : HelpdeskAccessGuard.Forbidden;
        });

    public Task<Result<PlatformHelpdeskIncidentDetailResponse>> DiagnosisAsync(Guid id, CancellationToken ct) =>
        OperationLog.RunAsync<PlatformHelpdeskIncidentDetailResponse>(logger, clock, "HelpdeskIncidentDiagnosis", async () =>
        {
            var row = await details.DiagnosisAsync(id, ct);
            if (row is null) return HelpdeskRequestErrors.NotFound;
            return new PlatformHelpdeskIncidentDetailResponse(row.Incident, row.Diagnosis);
        });
}

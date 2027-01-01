using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;

/// <summary>El ámbito ya está establecido. Nunca convierte una organización ausente en una operación de Plataforma.</summary>
public interface IHelpdeskIncidentSyncStep
{
    Task<Result> ExecuteAsync(Guid incidentId, CancellationToken ct);
    Task<Result> ExecutePlatformAsync(Guid incidentId, CancellationToken ct);
}

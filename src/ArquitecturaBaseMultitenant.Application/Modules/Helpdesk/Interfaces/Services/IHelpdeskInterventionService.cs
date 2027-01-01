using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;

/// <summary>Intervenciones explícitas de Plataforma sobre la entrega de un pedido.</summary>
public interface IHelpdeskInterventionService
{
    Task<Result<HelpdeskInterventionResponse>> GetAsync(Guid id, CancellationToken ct);
    Task<Result> ApplyAsync(Guid id, HelpdeskInterventionRequest request, CancellationToken ct);
}

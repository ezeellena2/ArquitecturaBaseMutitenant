using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;

/// <summary>
/// Paso posterior a la proyección. La entrega y la relectura releen el estado vigente y guardan sus propios
/// avances y esperas. Solo devuelven falla si no pudieron asentarlos y necesitan repetir el paso.
/// </summary>
public interface IHelpdeskSyncStep
{
    Task<Result> ExecuteAsync(Guid requestId, CancellationToken ct);
}

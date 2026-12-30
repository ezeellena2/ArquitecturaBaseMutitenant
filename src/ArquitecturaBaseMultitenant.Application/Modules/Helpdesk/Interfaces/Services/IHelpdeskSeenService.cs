using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;

/// <summary>El hilo entrega un comprobante por página continua. La pantalla lo devuelve al mostrarla.</summary>
public interface IHelpdeskSeenService
{
    string IssueReceipt(Guid requestId, Guid userId, Guid periodId, long seenRevision);
    Task<Result> MarkAsync(Guid requestId, long seenRevision, string receipt, CancellationToken ct);
}

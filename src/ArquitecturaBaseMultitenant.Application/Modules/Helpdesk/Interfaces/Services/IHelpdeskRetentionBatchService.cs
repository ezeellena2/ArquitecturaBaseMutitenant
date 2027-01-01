using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;

/// <summary>Cada operación de un lote tiene su propia transacción y vuelve a comprobar los vencimientos.</summary>
public interface IHelpdeskRetentionBatchService
{
    Task<Result<Guid[]>> VideoOwnersAsync(DateTime cutoffUtc, Guid after, int take, CancellationToken ct);
    Task<Result<int>> DeleteVideosAsync(DateTime cutoffUtc, int take, CancellationToken ct);
    Task<Result<int>> DeleteChatStepsAsync(DateTime nowUtc, int take, CancellationToken ct);
    Task<Result<Guid[]>> WithdrawAsync(Guid[] ids, bool reconciled, CancellationToken ct);
    Task<Result<Guid[]>> DeleteAsync(Guid[] ids, bool reconciled, CancellationToken ct);
}

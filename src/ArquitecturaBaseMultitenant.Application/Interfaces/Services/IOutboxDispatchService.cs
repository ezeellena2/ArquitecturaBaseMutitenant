using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Services;

/// <summary>
/// Reclama y confirma un mensaje en transacciones distintas; el transporte ocurre entre ambos pasos. Lo que no llegó al
/// transporte se devuelve a la cola.
/// </summary>
public interface IOutboxDispatchService
{
    Task<Result<IReadOnlyList<OutboxExpiredMessage>>> ExpireNextBatchAsync(IReadOnlyCollection<string> channels, CancellationToken cancellationToken);
    Task<Result> RecordExpiredAsync(string channel, Guid messageId, DateTime expiredAtUtc, CancellationToken cancellationToken);
    Task<Result<OutboxDispatchClaim?>> ClaimNextAsync(IReadOnlyCollection<string> channels, CancellationToken cancellationToken);
    Task<Result> CompleteAsync(Guid messageId, Guid leaseId, OutboxDeliveryReceipt receipt, CancellationToken cancellationToken);
    Task<Result> CompleteAcceptedAsync(OutboxDispatchClaim claim, OutboxDeliveryReceipt receipt, string originalPayload,
        CancellationToken cancellationToken) =>
        CompleteAsync(claim.MessageId, claim.LeaseId, receipt, cancellationToken);
    Task<Result> RecordSettlementAsync(string channel, Guid messageId, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Success());
    Task<Result> ReleaseAsync(Guid messageId, Guid leaseId, CancellationToken cancellationToken);
}

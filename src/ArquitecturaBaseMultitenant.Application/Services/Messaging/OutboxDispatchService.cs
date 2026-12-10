using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;
namespace ArquitecturaBaseMultitenant.Application.Services.Messaging;

/// <summary>Un límite por fase durable; nunca envía ni descifra payloads.</summary>
internal sealed class OutboxDispatchService(IUnitOfWork unitOfWork, IOutboxDispatchStore store,
    IEnumerable<IOutboxDeliveryObserver> observers, TimeProvider clock, ILogger<OutboxDispatchService> logger,
    IEnumerable<IOutboxAcceptanceContinuation>? acceptanceContinuations = null) : IOutboxDispatchService
{
    public Task<Result<IReadOnlyList<OutboxExpiredMessage>>> ExpireNextBatchAsync(IReadOnlyCollection<string> channels, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "ExpireOutbox", async () =>
        {
            ArgumentNullException.ThrowIfNull(channels);
            return await unitOfWork.ExecuteInTransactionAsync(async c =>
                Result.Success(await store.ExpireNextBatchAsync(channels, c)), CommitPolicy.OnSuccess, ct);
        });

    public Task<Result> RecordExpiredAsync(string channel, Guid messageId, DateTime expiredAtUtc, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "RecordExpiredOutbox", () =>
            unitOfWork.ExecuteInTransactionAsync(async c =>
            {
                ArgumentException.ThrowIfNullOrWhiteSpace(channel);
                foreach (var observer in observers.Where(value => value.Key == channel))
                    await observer.RecordExpiredAsync(messageId, expiredAtUtc, c);
                return Result.Success();
            }, CommitPolicy.OnSuccess, ct));

    public Task<Result<OutboxDispatchClaim?>> ClaimNextAsync(IReadOnlyCollection<string> channels, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "ClaimOutbox", async () =>
        {
            ArgumentNullException.ThrowIfNull(channels);
            return await unitOfWork.ExecuteInTransactionAsync(async c =>
                Result.Success(await store.ClaimNextAsync(channels, c)), CommitPolicy.OnSuccess, ct);
        });

    public Task<Result> CompleteAsync(Guid messageId, Guid leaseId, OutboxDeliveryReceipt receipt, CancellationToken ct) =>
        CompleteAsync(messageId, leaseId, receipt, null, null, ct);

    public Task<Result> CompleteAcceptedAsync(OutboxDispatchClaim claim, OutboxDeliveryReceipt receipt, string originalPayload,
        CancellationToken ct) =>
        CompleteAsync(claim.MessageId, claim.LeaseId, receipt, claim, originalPayload, ct);

    private Task<Result> CompleteAsync(Guid messageId, Guid leaseId, OutboxDeliveryReceipt receipt,
        OutboxDispatchClaim? claim, string? originalPayload, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "CompleteOutbox", () =>
            unitOfWork.ExecuteInTransactionAsync(async c =>
            {
                ArgumentNullException.ThrowIfNull(receipt);
                var channel = await store.CompleteAsync(messageId, leaseId, receipt, c);
                if (channel is not null)
                {
                    var nowUtc = clock.GetUtcNow().UtcDateTime;
                    if (receipt.IsAccepted)
                    {
                        foreach (var observer in observers.Where(value => value.Key == channel))
                            await observer.RecordAcceptedAsync(messageId, receipt, nowUtc, c);
                        if (claim is not null && originalPayload is not null)
                            foreach (var continuation in acceptanceContinuations ?? [])
                                if (continuation.Key == channel)
                                    await continuation.EnqueueAsync(claim, originalPayload, receipt, nowUtc, c);
                    }
                    else if (receipt.Outcome == Domain.Messaging.OutboxAttemptOutcome.Rejected)
                        foreach (var observer in observers.Where(value => value.Key == channel))
                            await observer.RecordRejectedAsync(messageId, receipt, nowUtc, c);
                }
                return Result.Success();
            }, CommitPolicy.OnSuccess, ct));

    public Task<Result> RecordSettlementAsync(string channel, Guid messageId, CancellationToken ct) =>
        OperationLog.RunQuietAsync(logger, clock, "RecordOutboxSettlement", () =>
            unitOfWork.ExecuteInTransactionAsync(async c =>
            {
                foreach (var observer in observers.Where(value => value.Key == channel && value.ObservesSettlements))
                    await observer.RecordSettlementAsync(messageId, c);
                return Result.Success();
            }, CommitPolicy.OnSuccess, ct));

    public Task<Result> ReleaseAsync(Guid messageId, Guid leaseId, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "ReleaseOutbox", () =>
            unitOfWork.ExecuteInTransactionAsync(async c =>
            {
                await store.ReleaseAsync(messageId, leaseId, c);
                return Result.Success();
            }, CommitPolicy.OnSuccess, ct));
}

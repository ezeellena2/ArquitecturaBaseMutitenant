using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Services.Messaging;

/// <summary>
/// Recibe y emite la señal <see cref="DrainOutbox"/> y delega el drenaje al puerto <see cref="IOutboxDrain"/>.
/// </summary>
internal sealed partial class OutboxDrainService(
    IOutboxDrain drain,
    IUnitOfWork unitOfWork,
    IMessageQueue messageQueue,
    TimeProvider timeProvider,
    ILogger<OutboxDrainService> logger) : IOutboxDrainService
{
    public Task<Result> ConsumeAsync(DrainOutbox message, CancellationToken cancellationToken) =>
        OperationLog.RunAsync(logger, timeProvider, "DrainOutbox", async () =>
        {
            ArgumentNullException.ThrowIfNull(message);
            await drain.DrainBackgroundAsync(cancellationToken);
            return Result.Success();
        });

    public Task GiveUpAsync(DrainOutbox message, CancellationToken cancellationToken) =>
        OperationLog.RunAsync(logger, timeProvider, "GiveUpDrainOutbox", () =>
        {
            LogExhausted(logger);
            return Task.FromResult(Result.Success());
        });

    [LoggerMessage(3410, LogLevel.Error, "Outbox drain exhausted its delivery attempts. Reconcile expired reservations before any resend.")]
    private static partial void LogExhausted(ILogger logger);

    public Task<Result> EnqueueSignalAsync(TimeSpan? delay, CancellationToken cancellationToken) =>
        OperationLog.RunAsync(logger, timeProvider, "EnqueueOutboxDrainSignal", () =>
            unitOfWork.ExecuteInTransactionAsync(async token =>
            {
                if (delay is { } wait && wait > TimeSpan.Zero)
                {
                    await messageQueue.SendAsync(new DrainOutbox(null), wait, token);
                }
                else
                {
                    await messageQueue.SendAsync(new DrainOutbox(null), token);
                }

                return Result.Success();
            }, CommitPolicy.OnSuccess, cancellationToken));
}

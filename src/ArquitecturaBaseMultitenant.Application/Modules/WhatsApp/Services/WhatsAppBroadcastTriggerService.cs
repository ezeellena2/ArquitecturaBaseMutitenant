using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Ejecuta las tandas pendientes de difusiones de la organización al dispararse <see cref="TriggerWhatsAppBroadcast"/> en
/// Wolverine (KAN-440), reencolando continuación inmediata si quedan más de <see cref="MaxBatchesPerRun"/> tandas.
/// </summary>
internal sealed class WhatsAppBroadcastTriggerService(
    IWhatsAppBroadcastDispatchService dispatch,
    WhatsAppBroadcastTriggerIssuer triggers,
    IUnitOfWork unitOfWork,
    TimeProvider clock,
    ILogger<WhatsAppBroadcastTriggerService> logger) : IWhatsAppBroadcastTriggerService
{
    private const int MaxBatchesPerRun = 20;

    public Task<Result> ConsumeAsync(TriggerWhatsAppBroadcast message, CancellationToken cancellationToken) =>
        OperationLog.RunAsync(logger, clock, "TriggerWhatsAppBroadcast", async () =>
        {
            ArgumentNullException.ThrowIfNull(message);

            var moreToWithdraw = false;
            for (var pauseBatch = 0; pauseBatch < MaxBatchesPerRun; pauseBatch++)
            {
                var step = await dispatch.PauseNextAsync(cancellationToken, message);
                if (step.IsFailure) return Result.Failure(step.Error);
                moreToWithdraw = step.Value;
                if (!moreToWithdraw) break;
            }

            var hasMore = false;
            for (var sendBatch = 0; !message.Closing && sendBatch < MaxBatchesPerRun; sendBatch++)
            {
                var step = await dispatch.DispatchNextAsync(cancellationToken, message);
                if (step.IsFailure) return Result.Failure(step.Error);
                if (step is not { IsSuccess: true, Value: true })
                {
                    hasMore = false;
                    break;
                }

                hasMore = sendBatch == MaxBatchesPerRun - 1;
            }

            if (hasMore || moreToWithdraw)
            {
                return await unitOfWork.ExecuteInTransactionAsync(async ct =>
                {
                    await triggers.ScheduleAtAsync(message, scheduledAtUtc: null, ct);
                    return Result.Success();
                }, CommitPolicy.OnSuccess, cancellationToken);
            }

            return Result.Success();
        });
}

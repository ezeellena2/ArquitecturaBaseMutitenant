using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Consume y reemite la señal <see cref="DrainWhatsAppInbound"/> sobre la cola <c>work</c>, delegando en
/// <see cref="IWhatsAppInboundDrain"/> (ADR 0076, KAN-423).
/// </summary>
internal sealed class WhatsAppInboundDrainService(
    IWhatsAppInboundDrain inboundDrain,
    IUnitOfWork unitOfWork,
    IMessageQueue queue,
    TimeProvider clock,
    ILogger<WhatsAppInboundDrainService> logger) : IWhatsAppInboundDrainService
{
    public Task<Result> ConsumeAsync(DrainWhatsAppInbound message, CancellationToken cancellationToken) =>
        OperationLog.RunAsync(logger, clock, "DrainWhatsAppInbound", async () =>
        {
            ArgumentNullException.ThrowIfNull(message);
            await inboundDrain.DrainBackgroundAsync(cancellationToken);
            return Result.Success();
        });

    public Task<Result> EnqueueSignalAsync(CancellationToken cancellationToken) =>
        OperationLog.RunAsync(logger, clock, "EnqueueWhatsAppInboundDrainSignal", () =>
            unitOfWork.ExecuteInTransactionAsync(async ct =>
            {
                await queue.SendAsync(new DrainWhatsAppInbound(null), ct);
                return Result.Success();
            }, CommitPolicy.OnSuccess, cancellationToken));
}

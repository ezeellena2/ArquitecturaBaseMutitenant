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
/// Consume y reemite la señal <see cref="DrainWhatsAppInbound"/> sobre la cola <c>whatsappinbound</c>, delegando en
/// <see cref="IWhatsAppInboundDrain"/> (ADR 0076, KAN-423).
/// </summary>
internal sealed class WhatsAppInboundDrainService(
    IWhatsAppInboundDrain inboundDrain,
    WhatsAppInboundRetryWriter retries,
    IUnitOfWork unitOfWork,
    IMessageQueue queue,
    TimeProvider clock,
    ILogger<WhatsAppInboundDrainService> logger) : IWhatsAppInboundDrainService
{
    public Task<Result> ConsumeAsync(DrainWhatsAppInbound message, CancellationToken cancellationToken) =>
        OperationLog.RunAsync(logger, clock, "DrainWhatsAppInbound", async () =>
        {
            ArgumentNullException.ThrowIfNull(message);
            var startedUtc = clock.GetUtcNow().UtcDateTime;
            await inboundDrain.DrainBackgroundAsync(cancellationToken);
            if (message.ReactivatedOrganizationId is null || message.ResumeUntilUtc is null) return Result.Success();
            return await unitOfWork.ExecuteInTransactionAsync(async ct =>
            {
                await retries.ContinueActivationAsync(message, startedUtc, ct);
                return Result.Success();
            }, CommitPolicy.OnSuccess, cancellationToken);
        });

    public Task<Result> EnqueueSignalAsync(TimeSpan delay, CancellationToken cancellationToken) =>
        OperationLog.RunAsync(logger, clock, "EnqueueWhatsAppInboundDrainSignal", () =>
            unitOfWork.ExecuteInTransactionAsync(async ct =>
            {
                await queue.SendAsync(new DrainWhatsAppInbound(), delay, ct);
                return Result.Success();
            }, CommitPolicy.OnSuccess, cancellationToken));
}

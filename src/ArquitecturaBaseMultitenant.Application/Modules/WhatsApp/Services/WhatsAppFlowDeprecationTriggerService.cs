using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Marca y depreca en Meta los Flows retirados de la organización al dispararse <see cref="CheckWhatsAppFlowDeprecation"/>
/// tras publicar o retirar una versión de formulario (KAN-440), revisando también vínculos cuya mirada previa en uso había
/// quedado diferida.
/// </summary>
internal sealed class WhatsAppFlowDeprecationTriggerService(
    IWhatsAppFlowDeprecationService deprecation,
    TimeProvider clock,
    ILogger<WhatsAppFlowDeprecationTriggerService> logger) : IWhatsAppFlowDeprecationTriggerService
{
    private const int MaxDeprecationsPerRun = 20;
    private static readonly TimeSpan OrganizationBudget = TimeSpan.FromMinutes(1);

    public Task<Result> ConsumeAsync(CheckWhatsAppFlowDeprecation message, CancellationToken cancellationToken) =>
        OperationLog.RunAsync(logger, clock, "CheckWhatsAppFlowDeprecation", async () =>
        {
            ArgumentNullException.ThrowIfNull(message);
            var started = clock.GetTimestamp();
            _ = await deprecation.MarkRetiredAsync(includeDeferred: true, cancellationToken);
            for (var turn = 0; turn < MaxDeprecationsPerRun && clock.GetElapsedTime(started) < OrganizationBudget; turn++)
            {
                if ((await deprecation.ReserveAsync(cancellationToken)) is not { IsSuccess: true, Value: { } work })
                {
                    break;
                }

                _ = await deprecation.DeprecateAsync(work, cancellationToken);
            }

            return Result.Success();
        });
}

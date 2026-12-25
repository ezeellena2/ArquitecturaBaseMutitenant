using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Marca y depreca en Meta los Flows retirados de la organización al dispararse <see cref="CheckWhatsAppFlowDeprecation"/>
/// tras publicar o retirar una versión de formulario (KAN-440), revisando también vínculos cuya mirada previa en uso había
/// quedado diferida. Un paso que falla vuelve a la cola: repetirlo no repite un retiro, porque cada turno se reserva y se cierra
/// con su número.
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
            var marked = await deprecation.MarkRetiredAsync(includeDeferred: true, cancellationToken);
            if (marked.IsFailure) return marked;

            for (var turn = 0; turn < MaxDeprecationsPerRun && clock.GetElapsedTime(started) < OrganizationBudget; turn++)
            {
                var reserved = await deprecation.ReserveAsync(cancellationToken);
                if (reserved.IsFailure) return reserved.Error;
                if (reserved.Value is not { } work) break;

                var deprecated = await deprecation.DeprecateAsync(work, cancellationToken);
                // El vínculo ya es de otro turno, que guarda su propio resultado.
                if (deprecated.IsFailure && deprecated.Error != WhatsAppErrors.FlowBindingStaleFence) return deprecated;
            }

            return Result.Success();
        });
}

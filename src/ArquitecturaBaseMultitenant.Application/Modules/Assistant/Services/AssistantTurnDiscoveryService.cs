using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>
/// Reserva en PostgreSQL la tanda de turnos listos de una copia (<c>FOR UPDATE SKIP LOCKED</c>) dentro de su propia unidad
/// de trabajo para que múltiples copias no reclamen los mismos turnos (KAN-120). Corre en cada vuelta del worker: una lectura
/// sin lock avisa si hay algo listo y, si no hay nada (lo de casi siempre), no abre la transacción. La reserva retiene cada
/// turno con <see cref="AssistantOptions.ReservationLeaseDuration"/>, que el claim de la misma copia extiende al lease entero.
/// </summary>
internal sealed class AssistantTurnDiscoveryService(
    IAssistantTurnRepository turns,
    IOptions<AssistantOptions> options,
    IUnitOfWork unitOfWork,
    TimeProvider clock,
    ILogger<AssistantTurnDiscoveryService> logger) : IAssistantTurnDiscoveryService
{
    public Task<Result<IReadOnlyList<AssistantTurnDiscovery>>> ReserveReadyAsync(CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "AssistantTurnDiscovery", async () =>
        {
            if ((await turns.ListReadyAsync(clock.GetUtcNow().UtcDateTime, ct)).Count == 0)
                return Result.Success<IReadOnlyList<AssistantTurnDiscovery>>([]);
            return await unitOfWork.ExecuteInTransactionAsync(async innerCt =>
                Result.Success(await turns.ReserveReadyAsync(clock.GetUtcNow().UtcDateTime, options.Value.ReservationLeaseDuration, innerCt)),
                CommitPolicy.OnSuccess, ct);
        });

    public Task<Result<AssistantTurnDiscovery?>> ReserveAsync(Guid turnId, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "AssistantTurnReserve", async () =>
        {
            var nowUtc = clock.GetUtcNow().UtcDateTime;
            if (!await turns.IsReadyAsync(turnId, nowUtc, ct))
                return Result.Success<AssistantTurnDiscovery?>(null);
            return await unitOfWork.ExecuteInTransactionAsync(async innerCt =>
                Result.Success(await turns.ReserveAsync(turnId, clock.GetUtcNow().UtcDateTime, options.Value.ReservationLeaseDuration, innerCt)),
                CommitPolicy.OnSuccess, ct);
        });
}

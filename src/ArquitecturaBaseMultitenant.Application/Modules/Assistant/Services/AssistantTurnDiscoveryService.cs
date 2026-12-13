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
    AssistantTurnSignalIssuer signals,
    IOptions<AssistantOptions> options,
    IUnitOfWork unitOfWork,
    TimeProvider clock,
    ILogger<AssistantTurnDiscoveryService> logger) : IAssistantTurnDiscoveryService
{
    internal static readonly TimeSpan GuardMargin = TimeSpan.FromSeconds(1);

    public Task<Result<AssistantTurnDiscovery?>> ReserveAsync(Guid turnId, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "AssistantTurnReserve", async () =>
        {
            var nowUtc = clock.GetUtcNow().UtcDateTime;
            if (!await turns.IsReadyAsync(turnId, nowUtc, ct))
                return await RearmGuardAsync(turnId, nowUtc, ct);
            return await unitOfWork.ExecuteInTransactionAsync(async innerCt =>
                Result.Success(await turns.ReserveAsync(turnId, clock.GetUtcNow().UtcDateTime, options.Value.ReservationLeaseDuration, innerCt)),
                CommitPolicy.OnSuccess, ct);
        });

    /// <summary>
    /// Una guardia que despierta con el lease vivo se vuelve a agendar para el vencimiento, más un margen para que el turno ya
    /// figure listo: queda una sola guardia viva por turno, en vez de una por latido (KAN-709).
    /// </summary>
    private async Task<Result<AssistantTurnDiscovery?>> RearmGuardAsync(Guid turnId, DateTime nowUtc, CancellationToken ct)
    {
        if (await turns.FindLiveLeaseExpiryAsync(turnId, nowUtc, ct) is not { } expiresAtUtc)
            return Result.Success<AssistantTurnDiscovery?>(null);
        return await unitOfWork.ExecuteInTransactionAsync(async innerCt =>
        {
            await signals.ScheduleGuardAsync(turnId, expiresAtUtc - nowUtc + GuardMargin, innerCt);
            return Result.Success<AssistantTurnDiscovery?>(null);
        }, CommitPolicy.OnSuccess, ct);
    }
}

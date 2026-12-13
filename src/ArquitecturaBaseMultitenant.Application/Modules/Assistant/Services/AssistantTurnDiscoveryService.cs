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

    /// <summary>Cuánto espera la guardia que encontró el turno listo pero bloqueado por otro (un latido o una reserva).</summary>
    internal static readonly TimeSpan ContendedGuardRetry = TimeSpan.FromSeconds(5);

    public Task<Result<AssistantTurnDiscovery?>> ReserveAsync(Guid turnId, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "AssistantTurnReserve", async () =>
        {
            var nowUtc = clock.GetUtcNow().UtcDateTime;
            if (!await turns.IsReadyAsync(turnId, nowUtc, ct))
            {
                if (await turns.FindLiveLeaseExpiryAsync(turnId, nowUtc, ct) is not { } expiresAtUtc)
                    return Result.Success<AssistantTurnDiscovery?>(null);
                return await ScheduleSuccessorAsync(turnId, expiresAtUtc - nowUtc + GuardMargin, ct);
            }
            return await unitOfWork.ExecuteInTransactionAsync(async innerCt =>
            {
                var reservedAtUtc = clock.GetUtcNow().UtcDateTime;
                if (await turns.ReserveAsync(turnId, reservedAtUtc, options.Value.ReservationLeaseDuration, innerCt) is { } reserved)
                    return Result.Success<AssistantTurnDiscovery?>(reserved);
                if (await NextGuardDelayAsync(turnId, reservedAtUtc, innerCt) is { } delay)
                    await signals.ScheduleGuardAsync(turnId, delay, innerCt);
                return Result.Success<AssistantTurnDiscovery?>(null);
            }, CommitPolicy.OnSuccess, ct);
        });

    /// <summary>
    /// Una guardia que despierta con el lease vivo se vuelve a agendar para el vencimiento, más un margen para que el turno ya
    /// figure listo: queda una sola guardia viva por turno, en vez de una por latido (KAN-709).
    /// </summary>
    private Task<Result<AssistantTurnDiscovery?>> ScheduleSuccessorAsync(Guid turnId, TimeSpan delay, CancellationToken ct) =>
        unitOfWork.ExecuteInTransactionAsync(async innerCt =>
        {
            await signals.ScheduleGuardAsync(turnId, delay, innerCt);
            return Result.Success<AssistantTurnDiscovery?>(null);
        }, CommitPolicy.OnSuccess, ct);

    /// <summary>
    /// La reserva perdida no consume la única guardia del turno (KAN-709): si sigue listo, otro tiene la fila bloqueada y se
    /// reintenta en unos segundos; si un latido lo renovó, la guardia pasa al nuevo vencimiento; terminado, no queda ninguna.
    /// </summary>
    private async Task<TimeSpan?> NextGuardDelayAsync(Guid turnId, DateTime nowUtc, CancellationToken ct)
    {
        if (await turns.IsReadyAsync(turnId, nowUtc, ct)) return ContendedGuardRetry;
        return await turns.FindLiveLeaseExpiryAsync(turnId, nowUtc, ct) is { } expiresAtUtc
            ? expiresAtUtc - nowUtc + GuardMargin
            : null;
    }
}

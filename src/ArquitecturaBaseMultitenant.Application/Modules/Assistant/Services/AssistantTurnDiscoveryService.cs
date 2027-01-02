using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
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
    AssistantTurnQueueGuard queue,
    IAssistantTurnNotifier notifier,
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
            var reserved = await unitOfWork.ExecuteInTransactionAsync(innerCt => ReserveReadyAsync(turnId, innerCt), CommitPolicy.OnSuccess, ct);
            if (reserved.IsFailure) return reserved.Error;
            // KAN-708: quien espera lo ve enseguida, sin esperar la próxima vuelta del stream.
            if (reserved.Value.Waiting) await notifier.NotifyUpdatedAsync(turnId, ct);
            return Result.Success(reserved.Value.Discovery);
        });

    /// <summary>
    /// KAN-708: la consulta que necesita lugar y no lo tiene queda pendiente y en espera, y el oyente queda libre para otra
    /// organización; la que lo tiene se toma y, si sobra lugar, despierta a la que sigue. Una reserva perdida porque otro tiene
    /// la fila no consume la única guardia del turno (KAN-709).
    /// </summary>
    private async Task<Result<(AssistantTurnDiscovery? Discovery, bool Waiting)>> ReserveReadyAsync(Guid turnId, CancellationToken ct)
    {
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var row = await turns.LockReadyAsync(turnId, nowUtc, ct);
        if (row is null)
        {
            if (await NextGuardDelayAsync(turnId, nowUtc, ct) is { } delay)
                await signals.ScheduleGuardAsync(turnId, delay, ct);
            return (null, false);
        }
        AssistantTurnPlace? place = null;
        if (AssistantTurnQueuePolicy.NeedsPlace(row, nowUtc))
        {
            place = await queue.AdmitAsync(row, nowUtc, ct);
            if (!place.Starts)
            {
                row.Wait(nowUtc);
                return (null, true);
            }
        }
        var lease = Guid.NewGuid();
        if (!row.Claim(lease, nowUtc, options.Value.ReservationLeaseDuration)) return (null, false);
        if (place is not null) await signals.WakeAfterStartAsync(row, place, nowUtc, ct);
        return (Discovery(row, lease), false);
    }

    private static AssistantTurnDiscovery Discovery(AssistantTurnWork row, Guid lease) =>
        new(row.Id, new ExecutionActor(row.OwnerUserId!.Value, row.Access, row.ScopeTenantId, row.Culture, row.TimeZoneId)
        {
            TenantKind = row.TenantKind,
            SessionStartedAtUtc = row.SessionStartedAtUtc,
            Channel = row.ChannelId is not null || row.Channel == AssistantTurnChannel.WhatsApp ? CapabilityChannel.WhatsApp : CapabilityChannel.Assistant,
        },
            row.EngineVersion <= AssistantTurnWork.CurrentEngineVersion, row.TraceParent, lease);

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

using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>
/// KAN-708: los lugares de las consultas del Inicio, entre todas las copias y en la base. Al reservar, cuenta con los locks de
/// sus lugares y decide (<see cref="AssistantTurnQueuePolicy"/>): la que no tiene lugar queda pendiente y en espera, sin ocupar
/// el oyente de la cola, y la despierta la que termina o la que empieza con lugar de sobra
/// (<see cref="AssistantTurnSignalIssuer.WakeAfterFinishAsync"/>).
/// </summary>
internal sealed class AssistantTurnQueueGuard(IAssistantTurnRepository turns, IAssistantTurnPlacesReader places)
{
    /// <summary>Con los locks de sus lugares, dentro de la transacción de la reserva.</summary>
    internal async Task<AssistantTurnPlace> AdmitAsync(AssistantTurnWork turn, DateTime nowUtc, CancellationToken ct)
    {
        var limits = await places.ReadTurnPlacesAsync(ct);
        var load = await turns.CountPlacesAsync(turn, nowUtc, lockPlaces: true, ct);
        return AssistantTurnQueuePolicy.Decide(load, limits, turn.Funding);
    }

    /// <summary>Lo que ve quien espera: si sigue esperando y cuántas tiene antes. Sin locks: es una lectura.</summary>
    internal async Task<AssistantQueueEventResponse?> ReadAsync(AssistantTurnWork turn, DateTime nowUtc, CancellationToken ct)
    {
        if (!AssistantTurnQueuePolicy.NeedsPlace(turn, nowUtc)) return null;
        var limits = await places.ReadTurnPlacesAsync(ct);
        var load = await turns.CountPlacesAsync(turn, nowUtc, lockPlaces: false, ct);
        var place = AssistantTurnQueuePolicy.Decide(load, limits, turn.Funding);
        return new AssistantQueueEventResponse(turn.Id, !place.Starts, place.Ahead);
    }
}

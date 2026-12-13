using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>
/// KAN-708: decide si una consulta del Inicio empieza o espera su lugar. En su organización empieza si las que corren más las
/// pendientes más viejas no llegan al tope (así esperan en orden de llegada); con la clave de Plataforma, además, si las que
/// corren con esa clave en todas las organizaciones no llegan al tope global. Las que tienen su propia clave no cuentan para el
/// global.
/// </summary>
internal static class AssistantTurnQueuePolicy
{
    /// <summary>
    /// Solo una consulta que va a llamar al proveedor necesita lugar: la pendiente y la que estaba en curso en una copia caída
    /// (su lease vencido ya no cuenta y otra pudo tomar su lugar). La que se detuvo, la de un motor más nuevo o la que venció sin
    /// haber esperado se cierran enseguida, sin llamar a nadie.
    /// </summary>
    internal static bool NeedsPlace(AssistantTurnWork turn, DateTime nowUtc) =>
        turn.ChannelId is null && !turn.StopRequested
        && (turn.Status == AssistantTurnStatus.Pending || turn.Status == AssistantTurnStatus.Running && turn.LeaseExpiresAtUtc <= nowUtc)
        && turn.EngineVersion <= AssistantTurnWork.CurrentEngineVersion
        && (turn.DeadlineAtUtc > nowUtc || turn.QueuedAtUtc is not null);

    internal static AssistantTurnPlace Decide(AssistantTurnLoad load, AssistantTurnPlaceLimitsRow limits, AssistantKeyFunding funding)
    {
        var platformKey = funding == AssistantKeyFunding.PlatformKey;
        var organizationFull = load.OrganizationRunning + load.OrganizationAhead >= limits.PerOrganization;
        var platformKeyFull = platformKey && load.PlatformKeyRunning >= limits.PlatformKey;
        if (organizationFull || platformKeyFull)
            return new(false, organizationFull ? load.OrganizationAhead : load.PlatformKeyAhead, false, false);
        var platformKeyRoom = platformKey && load.PlatformKeyRunning + 1 < limits.PlatformKey;
        // Despierta a otra solo si queda lugar también para las más viejas que todavía no se reservaron.
        var organizationRoom = load.OrganizationRunning + load.OrganizationAhead + 1 < limits.PerOrganization && (!platformKey || platformKeyRoom);
        return new(true, 0, organizationRoom, platformKeyRoom);
    }
}

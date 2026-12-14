using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;

/// <summary>KAN-708: las consultas a la vez que fijó Plataforma, leídas de la base en cada uso; sin fila, las de defecto.</summary>
public interface IAssistantTurnPlacesReader
{
    Task<AssistantTurnPlaceLimitsRow> ReadTurnPlacesAsync(CancellationToken ct);
}

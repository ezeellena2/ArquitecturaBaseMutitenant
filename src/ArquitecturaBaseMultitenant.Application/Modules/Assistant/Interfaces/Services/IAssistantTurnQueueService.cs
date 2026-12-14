using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;

/// <summary>KAN-708: si una consulta propia espera su lugar y cuántas tiene antes, para el stream de quien la mandó.</summary>
public interface IAssistantTurnQueueService
{
    /// <summary>Null si ya no está pendiente; <c>Assistant.Turn.NotFound</c> si no es de quien pregunta.</summary>
    Task<Result<AssistantQueueEventResponse?>> ReadAsync(Guid turnId, CancellationToken ct);
}

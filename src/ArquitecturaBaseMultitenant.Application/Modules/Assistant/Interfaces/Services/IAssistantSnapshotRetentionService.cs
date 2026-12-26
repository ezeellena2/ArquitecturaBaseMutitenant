using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;

/// <summary>Vacía las respuestas guardadas para repetir un pedido cuando se cumplen sus 24 horas.</summary>
public interface IAssistantSnapshotRetentionService
{
    /// <summary>Un lote del alcance activo en una sola transacción.</summary>
    Task<Result<int>> PurgeExpiredAsync(IReadOnlyCollection<Guid> operationIds, CancellationToken ct);
}

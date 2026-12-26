using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;

public interface IAssistantSnapshotRetentionService
{
    /// <summary>Un lote del alcance activo en una sola transacción.</summary>
    Task<Result<int>> PurgeExpiredAsync(IReadOnlyCollection<Guid> operationIds, CancellationToken ct);
}

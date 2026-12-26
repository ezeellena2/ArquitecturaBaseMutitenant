using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>Vacía un lote de respuestas vencidas en una transacción: si algo falla, el lote entero queda para la vuelta siguiente.</summary>
internal sealed class AssistantSnapshotRetentionService(IAssistantSnapshotRetentionRepository repository, IUnitOfWork unitOfWork,
    TimeProvider clock, ILogger<AssistantSnapshotRetentionService> logger) : IAssistantSnapshotRetentionService
{
    public Task<Result<int>> PurgeExpiredAsync(IReadOnlyCollection<Guid> operationIds, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "RetainAssistantSnapshots", () => unitOfWork.ExecuteInTransactionAsync(async c =>
            Result.Success(await repository.PurgeExpiredAsync(operationIds, clock.GetUtcNow().UtcDateTime, c)), CommitPolicy.OnSuccess, ct));
}

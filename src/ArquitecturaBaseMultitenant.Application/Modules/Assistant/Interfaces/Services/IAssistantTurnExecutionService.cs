using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;

/// <summary>
/// Consumidor y reencolador de rescate de <see cref="ExecuteAssistantTurn"/> sobre la cola dedicada <c>assistant</c>
/// (KAN-426, ADR 0076 §4).
/// </summary>
public interface IAssistantTurnExecutionService : IQueuedMessageConsumer<ExecuteAssistantTurn>
{
    Task<Result> EnqueueRescueAsync(IReadOnlyList<Guid> turnIds, CancellationToken cancellationToken);
}

using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>
/// Consume <see cref="ExecuteAssistantTurn"/> desde la cola dedicada <c>assistant</c> cuando
/// <see cref="AssistantOptions.TurnWorkerEnabled"/> está activo y reencola turnos varados desde Plataforma.
/// </summary>
internal sealed class AssistantTurnExecutionService(
    IAssistantTurnRunner runner,
    IOptions<AssistantOptions> options,
    IUnitOfWork unitOfWork,
    IMessageQueue messageQueue,
    TimeProvider clock,
    ILogger<AssistantTurnExecutionService> logger) : IAssistantTurnExecutionService
{
    public Task<Result> ConsumeAsync(ExecuteAssistantTurn message, CancellationToken cancellationToken) =>
        OperationLog.RunAsync(logger, clock, "ExecuteAssistantTurn", async () =>
        {
            ArgumentNullException.ThrowIfNull(message);
            if (!options.Value.TurnWorkerEnabled)
            {
                return Result.Success();
            }

            await runner.RunAsync(message.TurnId, cancellationToken);
            return Result.Success();
        });

    public Task<Result> EnqueueRescueAsync(IReadOnlyList<Guid> turnIds, CancellationToken cancellationToken) =>
        OperationLog.RunAsync(logger, clock, "EnqueueAssistantTurnRescue", () =>
        {
            ArgumentNullException.ThrowIfNull(turnIds);
            if (turnIds.Count == 0)
            {
                return Task.FromResult(Result.Success());
            }

            return unitOfWork.ExecuteInTransactionAsync(async ct =>
            {
                foreach (var turnId in turnIds)
                {
                    await messageQueue.SendAsync(new ExecuteAssistantTurn(turnId), ct);
                }

                return Result.Success();
            }, CommitPolicy.OnSuccess, cancellationToken);
        });
}

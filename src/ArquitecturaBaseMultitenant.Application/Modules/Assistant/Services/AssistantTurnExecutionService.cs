using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>
/// Consume <see cref="ExecuteAssistantTurn"/> desde la cola dedicada <c>assistant</c> y delega la corrida al puerto
/// <see cref="IAssistantTurnRunner"/> cuando <see cref="AssistantOptions.TurnWorkerEnabled"/> está activo.
/// </summary>
internal sealed class AssistantTurnExecutionService(
    IAssistantTurnRunner runner,
    IOptions<AssistantOptions> options,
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
}

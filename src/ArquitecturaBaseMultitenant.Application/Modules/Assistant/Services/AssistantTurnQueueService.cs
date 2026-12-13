using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>
/// KAN-708: lo que ve quien espera. Solo la consulta propia (la busca por dueño y acceso, como el stream), y solo un número:
/// nunca qué consultas tiene delante ni de quién son.
/// </summary>
internal sealed class AssistantTurnQueueService(IAssistantTurnRepository turns, ICurrentUser user, AssistantTurnQueueGuard queue,
    TimeProvider clock, ILogger<AssistantTurnQueueService> logger) : IAssistantTurnQueueService
{
    public Task<Result<AssistantQueueEventResponse?>> ReadAsync(Guid turnId, CancellationToken ct) =>
        OperationLog.RunQuietAsync<AssistantQueueEventResponse?>(logger, clock, "AssistantTurnQueueRead", async () =>
        {
            if (user.UserId is not { } owner || user.Access is not { } access) return AssistantErrors.TurnNotFound;
            if (await turns.GetAsync(owner, access, turnId, false, ct) is null) return AssistantErrors.TurnNotFound;
            var work = await turns.GetWorkAsync(turnId, false, ct);
            if (work is null || work.OwnerUserId != owner || work.Access != access) return AssistantErrors.TurnNotFound;
            return await queue.ReadAsync(work, clock.GetUtcNow().UtcDateTime, ct);
        });
}

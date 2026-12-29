using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Assistant;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;

/// <summary>Los pasos de un turno del Asistente, cada uno con su propia transacción: el motor llama al proveedor afuera de todas.</summary>
public interface IAssistantTurnService
{
    Task<Result<AssistantTurnExecution>> ClaimAsync(Guid turnId, Guid leaseId, CancellationToken ct);
    /// <summary>Revalida declaraciones y listas antes de volver a enviarlas al modelo.</summary>
    Task<Result<AssistantTurnExecution>> RefreshToolsAsync(AssistantTurnExecution turn, CancellationToken ct) =>
        Task.FromResult(Result.Success(turn));
    /// <summary>La pantalla desde la que se pregunta, releída; <paramref name="fits"/> dice si esos mensajes entran en el pedido.</summary>
    Task<Result<IReadOnlyList<Microsoft.Extensions.AI.ChatMessage>>> PreloadScreenContextAsync(Guid turnId, Guid leaseId,
        AssistantMessageContextResponse screenContext, Func<IReadOnlyList<Microsoft.Extensions.AI.ChatMessage>, bool> fits, CancellationToken ct) =>
        Task.FromResult(Result.Success<IReadOnlyList<Microsoft.Extensions.AI.ChatMessage>>([]));
    Task<Result> StartHomeAuthoringAsync(Guid turnId, Guid leaseId, int sequence, AssistantHomeAuthoringKind kind, CancellationToken ct) =>
        Task.FromResult<Result>(AssistantErrors.TurnNotFound);
    Task<Result> BeginCallAsync(Guid turnId, Guid leaseId, int sequence, CancellationToken ct);
    Task<Result<AssistantTitleCall?>> BeginTitleAsync(Guid turnId, Guid leaseId, CancellationToken ct);
    Task<Result> FinishTitleAsync(Guid turnId, Guid leaseId, uint conversationVersion, string? title, AssistantCallUsage? usage, CancellationToken ct);
    Task<Result> HeartbeatAsync(Guid turnId, Guid leaseId, CancellationToken ct);
    Task<Result> CheckpointAsync(Guid turnId, Guid leaseId, string? delta, AssistantCallUsage? usage, bool callEnded, CancellationToken ct);
    Task<Result> RecoverAsync(Guid turnId, Guid leaseId, CancellationToken ct);
    Task<Result> RecordToolAsync(Guid turnId, Guid leaseId, string key, AssistantToolState state, CancellationToken ct);
    Task<Result<AssistantToolExecution>> ExecuteToolAsync(Guid turnId, Guid leaseId, string key, JsonElement arguments, CancellationToken ct);
    Task<Result<AssistantToolExecution>> ExecuteToolAsync(AssistantTurnExecution turn, string key, JsonElement arguments,
        Func<AssistantToolExecution, AssistantToolExecution> admit, CancellationToken ct) =>
        ExecuteToolAsync(turn.TurnId, turn.LeaseId, key, arguments, turn.DocumentAuthoringExample, admit, ct);
    /// <summary>
    /// Corre una herramienta y anota lo que dejó: las personas, el enlace, los permisos que hay que volver a mirar y la propuesta o el
    /// reporte. Antes pasa por <paramref name="admit"/>, que devuelve lo que de verdad le llega a la IA: lo que no llegó, no se anota.
    /// </summary>
    Task<Result<AssistantToolExecution>> ExecuteToolAsync(Guid turnId, Guid leaseId, string key, JsonElement arguments,
        StructuredAuthoringExampleOffer? example, Func<AssistantToolExecution, AssistantToolExecution> admit, CancellationToken ct) =>
        ExecuteToolAsync(turnId, leaseId, key, arguments, ct);
    Task<Result> CompleteAsync(Guid turnId, Guid leaseId, string status, string? code, CancellationToken ct);
    Task<Result<bool>> CheckExecutionAsync(Guid turnId, Guid leaseId, CancellationToken ct);
    Task<Result<bool>> CanForwardAuthoringAsync(Guid turnId, Guid leaseId, IReadOnlySet<string> keys, CancellationToken ct) =>
        Task.FromResult(Result.Success(keys.Count == 0));
    Task<Result<AssistantTurnRead>> ReadAsync(Guid turnId, int afterSequence, CancellationToken ct);
    Task<Result<IdempotentReplayResponse>> ReplayAsync(IdempotentReference reference, CancellationToken ct);
}

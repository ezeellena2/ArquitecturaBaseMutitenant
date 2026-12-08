using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;

/// <summary>
/// Consumidor de <see cref="ExecuteAssistantTurn"/> sobre la cola dedicada <c>assistant</c> (KAN-426, ADR 0076 §4).
/// </summary>
public interface IAssistantTurnExecutionService : IQueuedMessageConsumer<ExecuteAssistantTurn>;

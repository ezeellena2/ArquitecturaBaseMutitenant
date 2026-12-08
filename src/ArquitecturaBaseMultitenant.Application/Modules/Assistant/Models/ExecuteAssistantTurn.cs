using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;

/// <summary>
/// Mensaje durable (<c>assistant.execute-turn</c>, <c>runsAsPlatform</c>, cola dedicada <c>assistant</c>, ADR 0076 §4 y
/// KAN-426) que dispara la ejecución del turno <paramref name="TurnId"/> entrando por el actor persistido en la fila.
/// </summary>
public sealed record ExecuteAssistantTurn(Guid TurnId, Guid? TenantId = null) : IQueuedMessage;

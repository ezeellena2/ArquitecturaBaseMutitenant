using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Models.Messaging;

/// <summary>
/// Señal sin datos personales (<c>messaging.drain-outbox</c>, <c>runsAsPlatform</c>, ADR 0076 §4 y KAN-422) que despierta
/// el drenaje de <c>OutboxMessage</c> en la cola <c>work</c>.
/// </summary>
public sealed record DrainOutbox(Guid? TenantId = null) : IQueuedMessage;

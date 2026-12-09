namespace ArquitecturaBaseMultitenant.Application.Models.Messaging;

/// <summary>Mensaje del outbox que venció en la cola antes de poder reclamarse (ADR 0066, KAN-471).</summary>
public sealed record OutboxExpiredMessage(Guid MessageId, string Channel, Guid? TenantId, DateTime ExpiredAtUtc);

namespace ArquitecturaBaseMultitenant.Application.Models.Messaging;

/// <summary>Orden estable del rescate al arrancar, incluso cuando el consumidor ya retiró la página anterior.</summary>
public sealed record RecoveryPosition(Guid Id, DateTime ReadyAtUtc, bool WaitingForCapacity);

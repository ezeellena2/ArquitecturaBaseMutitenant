using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Models.Auth;

/// <summary>
/// Señal sin datos personales (<c>identity.notify-account-recovery</c>, <c>runsAsPlatform</c>, ADR 0076 §4 y KAN-424) que
/// dispara el envío inmediato de avisos pendientes de recuperación de cuenta tras confirmar el pedido.
/// </summary>
public sealed record NotifyAccountRecovery(Guid? TenantId = null) : IQueuedMessage;

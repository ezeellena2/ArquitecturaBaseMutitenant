using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;

namespace ArquitecturaBaseMultitenant.Application.Common;

/// <summary>Un lugar ocupado no confirma el trabajo ajeno. La cola aplicará sus reintentos acotados.</summary>
internal static class QueuedWorkGuard
{
    internal static CancellationTokenSource LinkUntilLeaseLost(this IExclusiveSlot slot, CancellationToken ct) =>
        CancellationTokenSource.CreateLinkedTokenSource(ct, slot.LeaseLost);

    internal static async Task<IExclusiveSlot> TakeForDeliveryAsync(this IExclusiveSlots slots, string scope, Guid id, CancellationToken ct) =>
        await slots.TryTakeAsync(scope, id, ct) ?? throw new InvalidOperationException("Another delivery still owns this work.");
}

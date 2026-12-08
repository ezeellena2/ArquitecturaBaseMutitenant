namespace ArquitecturaBaseMultitenant.Domain.Idempotency;

/// <summary>
/// Vínculo durable de operaciones de Plataforma o sin <c>TenantId</c> en <c>platform."PlatformDurableIdempotencyBindings"</c>
/// (ADR 0077 §3, KAN-457).
/// </summary>
public sealed class PlatformDurableIdempotencyBinding : DurableIdempotencyBindingBase
{
    private PlatformDurableIdempotencyBinding() { }

    public static PlatformDurableIdempotencyBinding Create(
        Guid ownerUserId,
        Guid key,
        string kind,
        string route,
        string bodyHash,
        Guid targetId,
        DateTime nowUtc)
    {
        var binding = new PlatformDurableIdempotencyBinding();
        binding.Initialize(ownerUserId, key, kind, route, bodyHash, targetId, nowUtc);
        return binding;
    }
}

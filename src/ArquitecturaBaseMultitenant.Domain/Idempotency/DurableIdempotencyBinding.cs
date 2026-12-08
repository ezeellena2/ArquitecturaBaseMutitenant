using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.Idempotency;

/// <summary>
/// Vínculo durable privado de un alcance con <c>TenantId</c> (organización <c>business</c> o espacio personal <c>consumer</c>),
/// protegido por filtro EF <c>"Tenant"</c>, <c>FORCE RLS</c> y trigger <c>prevent_tenant_change</c> (ADR 0077 §3, KAN-457).
/// </summary>
public sealed class DurableIdempotencyBinding : DurableIdempotencyBindingBase, ITenantOwned
{
    private DurableIdempotencyBinding() { }

    public Guid TenantId { get; private set; }

    public static DurableIdempotencyBinding Create(
        Guid ownerUserId,
        Guid key,
        string kind,
        string route,
        string bodyHash,
        Guid targetId,
        DateTime nowUtc)
    {
        var binding = new DurableIdempotencyBinding();
        binding.Initialize(ownerUserId, key, kind, route, bodyHash, targetId, nowUtc);
        return binding;
    }
}

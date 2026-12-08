using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.Idempotency;

/// <summary>
/// Vínculo transaccional de idempotencia <c>DurableReference</c> en el núcleo (ADR 0077 §3, KAN-457): conserva solo la clave HTTP,
/// el dueño, la ruta lógica, el hash del cuerpo y el identificador del recurso confirmado (<see cref="Kind"/>, <see cref="TargetId"/>),
/// sin mezclar columnas HTTP en las tablas de negocio.
/// </summary>
public abstract class DurableIdempotencyBindingBase : Entity
{
    protected DurableIdempotencyBindingBase() { }

    public Guid OwnerUserId { get; private set; }
    public Guid Key { get; private set; }
    public string Kind { get; private set; } = string.Empty;
    public string Route { get; private set; } = string.Empty;
    public string BodyHash { get; private set; } = string.Empty;
    public Guid TargetId { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }

    public bool Matches(string bodyHash, string route) =>
        string.Equals(BodyHash, bodyHash, StringComparison.Ordinal)
        && string.Equals(Route, route, StringComparison.Ordinal);

    protected void Initialize(
        Guid ownerUserId,
        Guid key,
        string kind,
        string route,
        string bodyHash,
        Guid targetId,
        DateTime nowUtc)
    {
        if (ownerUserId == Guid.Empty) throw new ArgumentException("An owner user ID is required.", nameof(ownerUserId));
        if (key == Guid.Empty) throw new ArgumentException("An idempotency key is required.", nameof(key));
        if (targetId == Guid.Empty) throw new ArgumentException("A target resource ID is required.", nameof(targetId));
        ArgumentException.ThrowIfNullOrWhiteSpace(kind);
        ArgumentException.ThrowIfNullOrWhiteSpace(route);
        ArgumentException.ThrowIfNullOrWhiteSpace(bodyHash);
        if (kind.Length > TextLimits.IdempotencyKind) throw new ArgumentOutOfRangeException(nameof(kind));
        if (route.Length > TextLimits.IdempotencyRoute) throw new ArgumentOutOfRangeException(nameof(route));
        if (bodyHash.Length > TextLimits.IdempotencyBodyHash) throw new ArgumentOutOfRangeException(nameof(bodyHash));
        if (nowUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("The instant must be UTC.", nameof(nowUtc));

        OwnerUserId = ownerUserId;
        Key = key;
        Kind = kind;
        Route = route;
        BodyHash = bodyHash;
        TargetId = targetId;
        CreatedAtUtc = nowUtc;
    }
}

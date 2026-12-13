using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.Assistant;

/// <summary>Resultado de una lectura ya cobrada pendiente de que el consumidor selle su propio estado.</summary>
public sealed class AssistantDocumentWorkResult : Entity, ITenantOwned
{
    private AssistantDocumentWorkResult() { }
    private AssistantDocumentWorkResult(Guid id) : base(id) { }

    public Guid TenantId { get; private set; }
    public byte[] ProtectedResult { get; private set; } = [];
    public DateTime ExpiresAtUtc { get; private set; }

    public static AssistantDocumentWorkResult Create(Guid operationId, byte[] protectedResult, DateTime expiresAtUtc)
    {
        if (operationId == Guid.Empty || expiresAtUtc.Kind != DateTimeKind.Utc)
            throw new ArgumentException("A document operation and a UTC expiry are required.");
        if (protectedResult is not { Length: > 0 }) throw new ArgumentException("A protected result is required.", nameof(protectedResult));
        return new(operationId) { ProtectedResult = protectedResult, ExpiresAtUtc = expiresAtUtc };
    }
}

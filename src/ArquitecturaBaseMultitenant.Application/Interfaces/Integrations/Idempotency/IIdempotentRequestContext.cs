using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;

public interface IIdempotentRequestContext
{
    IdempotentRequest? Request { get; }

    /// <summary>Autorización del canal durante el guardado de una acción o su reconstrucción.</summary>
    ICapabilityCaller? ActionCaller => null;

    (Guid TenantId, Guid OwnerId)? ActionOwner => null;

    /// <summary>Solo durante la escritura autorizada de MCP que no usa una clave de idempotencia.</summary>
    (Guid TenantId, Guid CredentialId)? UnreservedMcpOwner => null;

    void CommitBinding(string kind, Guid targetId);
}

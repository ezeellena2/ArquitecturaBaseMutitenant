using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Interceptors;

/// <summary>Traduce el usuario y acceso actuales al actor que guarda la auditoría. Si no hay identidad, registra una acción de sistema.</summary>
internal static class AuditActorResolver
{
    /// <summary>La recuperación conserva al solicitante pero no abre una escritura. Origin no acredita el canal.</summary>
    internal static (AuditActorKind Kind, Guid? Id, CapabilityChannel? Channel) ForWrite(
        ICurrentUser currentUser, Guid tenantId, IIdempotentRequestContext? operation, bool bySystem = false)
    {
        if (bySystem) return (AuditActorKind.System, null, null);
        var (kind, id) = Resolve(currentUser);
        if (operation?.UnreservedMcpOwner is { } mcp)
        {
            if (operation.Request is not null || operation.ActionCaller is not null || operation.ActionOwner is not null
                || tenantId == Guid.Empty || tenantId != mcp.TenantId || currentUser.Access != Access.Business
                || kind != AuditActorKind.Integration || id != mcp.CredentialId)
                throw new InvalidOperationException("The MCP write does not match the authenticated integration.");
            return (kind, id, CapabilityChannel.Mcp);
        }
        if (operation?.ActionCaller is null && operation?.ActionOwner is null) return (kind, id, null);

        if (operation?.ActionCaller is not { Access: Access.Business } caller || operation.Request is null
            || currentUser.Access != Access.Business || tenantId == Guid.Empty || id is not { } owner
            || operation.ActionOwner != (tenantId, owner))
            throw new InvalidOperationException("An audit entry requires the active owner of the reserved action.");

        return (kind, caller.Channel) switch
        {
            (AuditActorKind.User, CapabilityChannel.WhatsApp) when currentUser.IntegrationCredentialId is null
                => (kind, owner, CapabilityChannel.WhatsApp),
            (AuditActorKind.Integration, CapabilityChannel.Mcp) => (kind, owner, CapabilityChannel.Mcp),
            _ => throw new InvalidOperationException("The action channel does not match the authenticated audit actor."),
        };
    }

    public static (AuditActorKind Kind, Guid? Id) Resolve(ICurrentUser currentUser)
    {
        ArgumentNullException.ThrowIfNull(currentUser);
        if (currentUser.IntegrationCredentialId is { } credentialId && credentialId != Guid.Empty)
            return (AuditActorKind.Integration, credentialId);

        if (currentUser.UserId is not { } userId || userId == Guid.Empty)
        {
            return (AuditActorKind.System, null);
        }

        return (currentUser.Access == Access.Platform
            ? AuditActorKind.PlatformOperator
            : AuditActorKind.User, userId);
    }
}

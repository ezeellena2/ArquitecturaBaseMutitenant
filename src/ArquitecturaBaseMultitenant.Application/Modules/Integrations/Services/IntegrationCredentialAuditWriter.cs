using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Integrations.Services;

internal sealed class IntegrationCredentialAuditWriter(ICurrentUser currentUser, ITenantContext tenantContext,
    ISecurityEventRepository events, IRequestInfo requestInfo)
{
    internal void Record(SecurityEventType type, string? reason, DateTime utcNow)
    {
        if (currentUser.Access != Access.Platform) return;
        var actorId = currentUser.UserId ?? throw new InvalidOperationException("The operator is missing.");
        events.Add(SecurityEvent.ForTenantAdministration(type, actorId, tenantContext.RequiredTenantId,
            reason!, utcNow).WithRequestIp(requestInfo.IpAddress));
    }
}

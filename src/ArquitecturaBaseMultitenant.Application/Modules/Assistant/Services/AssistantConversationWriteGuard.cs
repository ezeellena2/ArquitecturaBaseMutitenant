using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

internal sealed class AssistantConversationWriteGuard(ICurrentUser user, IIdempotentRequestContext idempotency, ITenantContext tenant)
{
    internal Guid Owner => user.UserId ?? throw new InvalidOperationException("A session is required.");
    internal Access Access => user.Access ?? throw new InvalidOperationException("An access is required.");
    internal IdempotentRequest Request => idempotency.Request ?? throw new InvalidOperationException("A durable request context is required.");

    internal bool Matches(Guid owner, Access access, Guid? tenantId) => owner == Owner && access == Access && tenantId == tenant.TenantId;
}

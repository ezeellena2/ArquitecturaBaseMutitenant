using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Interceptors;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Repositories;

/// <summary>Agrega un evento explícito al mismo ChangeTracker que guardará el UnitOfWork.</summary>
internal sealed class AuditLog(
    ApplicationDbContext context,
    ITenantContext tenantContext,
    ICurrentUser currentUser,
    TimeProvider timeProvider,
    IIdempotentRequestContext? operation = null) : IAuditLog
{
    public void Record(AuditAction action, string entityType, Guid entityId, IReadOnlyDictionary<string, object?> data,
        DateTime? occurredAtUtc = null, bool bySystem = false)
    {
        ArgumentNullException.ThrowIfNull(data);
        var tenantId = tenantContext.RequiredTenantId;
        var actor = AuditActorResolver.ForWrite(currentUser, tenantId, operation, bySystem);
        context.Add(AuditEntry.Create(tenantId, actor.Kind, actor.Id,
            action, entityType, entityId, JsonSerializer.Serialize(data),
            occurredAtUtc ?? timeProvider.GetUtcNow().UtcDateTime, actor.Channel));
    }
}

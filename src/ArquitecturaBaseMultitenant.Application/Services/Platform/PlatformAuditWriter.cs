using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Services.Platform;

/// <summary>Agrega el SecurityEvent del operador con su destino, el diff técnico y la IP enmascarada.</summary>
internal sealed class PlatformAuditWriter(ICurrentUser currentUser, ISecurityEventRepository events,
    TimeProvider clock, IRequestInfo requestInfo, IAuditLog auditLog)
{
    internal void RecordModuleDecision(ModuleRequest request, string reason)
    {
        var changes = new SecurityEventChanges();
        changes.AddSubject("moduleRequest", request.Id);
        changes.AddEnum("modules." + request.FeatureKey + ".request", ModuleRequestState.Pending, request.State);
        Record(request.TenantId, request.State == ModuleRequestState.Approved
            ? SecurityEventType.ModuleRequestApproved : SecurityEventType.ModuleRequestRejected, reason, changes);
        auditLog.Record(AuditAction.Updated, nameof(ModuleRequest), request.Id, new Dictionary<string, object?>
        {
            ["featureKey"] = request.FeatureKey,
            ["state"] = request.State.ToString(),
            ["expiresOn"] = request.ExpiresOn,
            ["publicReason"] = request.PublicReason,
        });
    }

    internal void RecordFeatures(Guid tenantId, string reason, SecurityEventChanges changes)
    {
        if (currentUser.Access != Access.Platform || currentUser.UserId is not { } id)
            throw new InvalidOperationException("An authenticated platform operator is required.");
        events.Add(SecurityEvent.ForTenantFeatures(AuditActorKind.PlatformOperator, id, tenantId, reason,
            clock.GetUtcNow().UtcDateTime).WithEvidence(changes, requestInfo.IpAddress));
    }

    internal void Record(Guid tenantId, SecurityEventType type, string reason, SecurityEventChanges changes)
    {
        if (currentUser.Access != Access.Platform || currentUser.UserId is not { } id)
            throw new InvalidOperationException("An authenticated platform operator is required.");
        events.Add(SecurityEvent.ForTenantAdministration(type, id, tenantId, reason,
            clock.GetUtcNow().UtcDateTime).WithEvidence(changes, requestInfo.IpAddress));
    }

    /// <summary>El operador autenticado que actúa; lo guarda la decisión de un pedido de recuperación.</summary>
    internal Guid CurrentOperatorId() =>
        currentUser.Access == Access.Platform && currentUser.UserId is { } id
            ? id
            : throw new InvalidOperationException("An authenticated platform operator is required.");

    internal void RecordModuleOffer(string reason, SecurityEventChanges changes) =>
        events.Add(SecurityEvent.ForModuleOffer(CurrentOperatorId(), reason, clock.GetUtcNow().UtcDateTime)
            .WithEvidence(changes, requestInfo.IpAddress));

    internal void RecordLegalPublication(string reason, SecurityEventChanges changes) =>
        events.Add(SecurityEvent.ForLegalPublication(CurrentOperatorId(), reason, clock.GetUtcNow().UtcDateTime)
            .WithEvidence(changes, requestInfo.IpAddress));

    internal void RecordOperator(Guid accountId, SecurityEventType type, string reason, SecurityEventChanges changes) =>
        events.Add(SecurityEvent.ForPlatformOperatorAdministration(type, CurrentOperatorId(), accountId, reason,
            clock.GetUtcNow().UtcDateTime).WithEvidence(changes, requestInfo.IpAddress));

    /// <summary>«Restablecer autenticador» (E9): autor, destino y el motivo que escribió el operador.</summary>
    internal void RecordAuthenticatorReset(Guid accountId, string reason) =>
        events.Add(SecurityEvent.ForPlatformSecondFactor(SecurityEventType.PlatformAuthenticatorReset, CurrentOperatorId(),
            accountId, reason, clock.GetUtcNow().UtcDateTime).WithRequestIp(requestInfo.IpAddress));

    internal void RecordRecovery(Guid? accountId, SecurityEventType type, string reason, SecurityEventChanges changes) =>
        events.Add(SecurityEvent.ForAccountRecovery(type, CurrentOperatorId(), accountId, reason,
            clock.GetUtcNow().UtcDateTime).WithEvidence(changes, requestInfo.IpAddress));

    internal void RecordAccount(Guid accountId, SecurityEventType type, string reason, SecurityEventChanges changes)
    {
        if (currentUser.Access != Access.Platform || currentUser.UserId is not { } id)
            throw new InvalidOperationException("An authenticated platform operator is required.");
        events.Add(SecurityEvent.ForAccountAdministration(type, id, accountId, reason,
            clock.GetUtcNow().UtcDateTime).WithEvidence(changes, requestInfo.IpAddress));
    }
}

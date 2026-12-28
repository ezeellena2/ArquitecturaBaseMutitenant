using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.Features;

/// <summary>Pedido de una organización. Cancelar permite reabrir la misma fila y las decisiones se conservan.</summary>
public sealed class ModuleRequest : Entity, IVersioned
{
    private ModuleRequest() { }

    public Guid TenantId { get; private set; }
    public string FeatureKey { get; private set; } = string.Empty;
    public ModuleRequestState State { get; private set; }
    public Guid RequestedByUserId { get; private set; }
    public DateTime RequestedAtUtc { get; private set; }
    public Guid? DecidedByUserId { get; private set; }
    public DateTime? DecidedAtUtc { get; private set; }
    public string? Reason { get; private set; }
    public string? PublicReason { get; private set; }
    public DateOnly? ExpiresOn { get; private set; }
    public uint Version { get; private set; }

    public static ModuleRequest Create(Guid tenantId, string featureKey, Guid userId, DateTime nowUtc)
    {
        if (tenantId == Guid.Empty) throw new ArgumentException("An organization is required.", nameof(tenantId));
        if (string.IsNullOrWhiteSpace(featureKey) || featureKey.Length > TextLimits.ShortName)
            throw new ArgumentException("An installed module key is required.", nameof(featureKey));
        var row = new ModuleRequest { TenantId = tenantId, FeatureKey = featureKey };
        row.Open(userId, nowUtc);
        return row;
    }

    public Result Reopen(Guid userId, DateTime nowUtc)
    {
        if (State == ModuleRequestState.Pending) return ModuleRequestErrors.AlreadyPending;
        if (State != ModuleRequestState.Canceled) return ModuleRequestErrors.NotPending;
        Open(userId, nowUtc);
        return Result.Success();
    }

    private void Open(Guid userId, DateTime nowUtc)
    {
        if (userId == Guid.Empty) throw new ArgumentException("A requester is required.", nameof(userId));
        if (nowUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC is required.", nameof(nowUtc));
        RequestedByUserId = userId;
        RequestedAtUtc = nowUtc;
        State = ModuleRequestState.Pending;
    }

    public Result Cancel()
    {
        if (State != ModuleRequestState.Pending) return ModuleRequestErrors.NotPending;
        State = ModuleRequestState.Canceled;
        return Result.Success();
    }

    public Result Approve(Guid operatorId, DateTime nowUtc, string reason, DateOnly? expiresOn) =>
        Decide(operatorId, nowUtc, reason, ModuleRequestState.Approved, expiresOn);

    public Result Reject(Guid operatorId, DateTime nowUtc, string publicReason) =>
        Decide(operatorId, nowUtc, publicReason, ModuleRequestState.Rejected, null);

    private Result Decide(Guid operatorId, DateTime nowUtc, string reason, ModuleRequestState decision, DateOnly? expiresOn)
    {
        if (State != ModuleRequestState.Pending) return ModuleRequestErrors.NotPending;
        if (operatorId == Guid.Empty) throw new ArgumentException("An operator is required.", nameof(operatorId));
        if (nowUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC is required.", nameof(nowUtc));
        if (string.IsNullOrWhiteSpace(reason) || reason.Length > TextLimits.Description)
            throw new ArgumentException("A validated reason is required.", nameof(reason));
        DecidedByUserId = operatorId;
        DecidedAtUtc = nowUtc;
        if (decision == ModuleRequestState.Approved) Reason = reason;
        else PublicReason = reason;
        ExpiresOn = expiresOn;
        State = decision;
        return Result.Success();
    }
}

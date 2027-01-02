using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Domain.Features;

/// <summary>Excepción de Plataforma para una única organización y clave. El fin es exclusivo.</summary>
public sealed class TenantLimitOverride : Entity, IGlobalSecurityAudited, IVersioned
{
    public const int MaxKeyLength = 80;
    private TenantLimitOverride() { }

    SecurityEventType IGlobalSecurityAudited.SecurityEventType => SecurityEventType.TenantLimitOverrideChanged;
    Guid? IGlobalSecurityAudited.SecurityEventTargetTenantId => TenantId;
    public Guid TenantId { get; private set; }
    public string LimitKey { get; private set; } = string.Empty;
    public decimal Value { get; private set; }
    public string? Currency { get; private set; }
    public DateOnly? ExpiresOn { get; private set; }
    public DateTime? ExpiresAtUtc { get; private set; }
    public string Reason { get; private set; } = string.Empty;
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedBy { get; private set; }
    public DateTime? ModifiedAtUtc { get; private set; }
    public Guid? ModifiedBy { get; private set; }
    public uint Version { get; private set; }

    public static TenantLimitOverride Create(Guid tenantId, string key, int? count, Money? amount, DateOnly? expiresOn, DateTime? expiresAtUtc, string reason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        if (tenantId == Guid.Empty || key.Length > MaxKeyLength) throw new ArgumentException("Invalid module limit target.");
        var row = new TenantLimitOverride { TenantId = tenantId, LimitKey = key };
        row.Update(count, amount, expiresOn, expiresAtUtc, reason);
        return row;
    }

    public void Update(int? count, Money? amount, DateOnly? expiresOn, DateTime? expiresAtUtc, string reason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        if ((count is null) == (amount is null) || count is < 0
            || amount is { } budget && (budget.Amount is < 0 or >= 100_000_000_000_000m || budget.Round(4).Amount != budget.Amount)
            || reason.Length > TextLimits.Description || expiresOn.HasValue != expiresAtUtc.HasValue
            || expiresAtUtc is { Kind: not DateTimeKind.Utc })
            throw new ArgumentException("Expected a validated limit override.");

        Value = amount?.Amount ?? count!.Value;
        Currency = amount?.Currency.Value;
        ExpiresOn = expiresOn;
        ExpiresAtUtc = expiresAtUtc;
        Reason = reason.Trim();
    }
}

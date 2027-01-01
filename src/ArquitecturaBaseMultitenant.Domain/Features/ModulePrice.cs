using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Domain.Features;

/// <summary>Revisión mensual inmutable. El vencimiento del aviso se fija junto con el precio y los topes.</summary>
public sealed class ModulePrice : Entity, IGlobalSecurityAudited, IVersioned, IGrowsWithoutBound
{
    private ModulePrice() { }
    private ModulePrice(Guid id) : base(id) { }

    SecurityEventType IGlobalSecurityAudited.SecurityEventType => SecurityEventType.ModulePricePublished;
    Guid? IGlobalSecurityAudited.SecurityEventTargetTenantId => null;
    public string FeatureKey { get; private set; } = string.Empty;
    public decimal Amount { get; private set; }
    public string Currency { get; private set; } = string.Empty;
    public string Interval { get; private set; } = "Month";
    public DateOnly StartsOn { get; private set; }
    public string TimeZoneId { get; private set; } = string.Empty;
    public DateTime StartsAtUtc { get; private set; }
    public string Limits { get; private set; } = string.Empty;
    public int NoticeDays { get; private set; }
    public DateTime NoticeDueAtUtc { get; private set; }
    public uint TermsRevision { get; private set; }
    public string Reason { get; private set; } = string.Empty;
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedBy { get; private set; }
    public DateTime? ModifiedAtUtc { get; private set; }
    public Guid? ModifiedBy { get; private set; }
    public uint Version { get; private set; }

    public static ModulePrice Create(Guid id, string key, Money amount, DateOnly startsOn, string zone,
        DateTime startsAtUtc, string limits, int noticeDays, DateTime noticeDueAtUtc, uint termsRevision, string reason)
    {
        ArgumentNullException.ThrowIfNull(amount);
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentException.ThrowIfNullOrWhiteSpace(zone);
        ArgumentException.ThrowIfNullOrWhiteSpace(limits);
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        if (startsAtUtc.Kind != DateTimeKind.Utc || noticeDueAtUtc.Kind != DateTimeKind.Utc
            || noticeDueAtUtc >= startsAtUtc || !Settings.PlatformSettings.IsModuleTermValid(noticeDays)
            || amount.Amount <= 0 || amount.Round(2).Amount != amount.Amount || reason.Length > TextLimits.Description)
            throw new ArgumentException("Expected a validated price publication.");

        return new ModulePrice(id)
        {
            FeatureKey = key,
            Amount = amount.Amount,
            Currency = amount.Currency.Value,
            StartsOn = startsOn,
            TimeZoneId = zone,
            StartsAtUtc = startsAtUtc,
            Limits = limits,
            NoticeDays = noticeDays,
            NoticeDueAtUtc = noticeDueAtUtc,
            TermsRevision = termsRevision,
            Reason = reason.Trim(),
        };
    }
}

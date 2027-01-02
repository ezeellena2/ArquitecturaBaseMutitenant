using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.Features;

/// <summary>
/// La única prueba gratis de un módulo en una organización. Su existencia la da por usada para siempre, aunque cambien las personas,
/// y conserva el día y la zona que se prometieron al empezarla.
/// </summary>
public sealed class ModuleTrial : Entity, IVersioned
{
    private ModuleTrial() { }

    public Guid TenantId { get; private set; }
    public string FeatureKey { get; private set; } = string.Empty;
    public DateTime StartedAtUtc { get; private set; }
    public int Days { get; private set; }
    public string TimeZoneId { get; private set; } = string.Empty;
    public DateOnly EndsOn { get; private set; }
    public DateTime EndsAtUtc { get; private set; }
    public Guid StartedByUserId { get; private set; }
    public uint Version { get; private set; }

    public static ModuleTrial Start(Guid tenantId, string featureKey, Guid userId, DateTime startedAtUtc, int days,
        string timeZoneId, DateOnly endsOn, DateTime endsAtUtc)
    {
        if (tenantId == Guid.Empty || userId == Guid.Empty) throw new ArgumentException("An organization and its member are required.");
        if (string.IsNullOrWhiteSpace(featureKey) || featureKey.Length > TextLimits.ShortName || string.IsNullOrWhiteSpace(timeZoneId))
            throw new ArgumentException("An installed module and a time zone are required.", nameof(featureKey));
        if (startedAtUtc.Kind != DateTimeKind.Utc || endsAtUtc.Kind != DateTimeKind.Utc || endsAtUtc <= startedAtUtc || days < 1)
            throw new ArgumentException("A UTC period is required.", nameof(endsAtUtc));
        return new ModuleTrial
        {
            TenantId = tenantId,
            FeatureKey = featureKey,
            StartedByUserId = userId,
            StartedAtUtc = startedAtUtc,
            Days = days,
            TimeZoneId = timeZoneId,
            EndsOn = endsOn,
            EndsAtUtc = endsAtUtc,
        };
    }
}
